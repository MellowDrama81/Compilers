using System.Runtime.CompilerServices;

namespace Mellow.EcmaScript.Values
{
    /// <summary>Identifies a WeakMap or WeakSet in its keys' <see cref="WeakEntries"/>. The collection's finalizer marks it dead.</summary>
    internal sealed class WeakCollectionToken
    {
        private volatile bool dead;

        internal bool Dead => dead;

        internal void MarkDead() => dead = true;
    }

    /// <summary>
    /// The WeakMap and WeakSet entries of one key, held by the key itself.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A key keeps its values alive, and nothing else refers to them, so an entry goes when its key does, even when the
    /// value refers back to the key. A collection only needs its token, and a key drops entries whose collection has
    /// died the next time its entries change. Until then those values stay alive with the key, which the standard
    /// permits: it never requires an object to be collected.
    /// </para>
    /// <para>
    /// A .NET <see cref="ConditionalWeakTable{TKey,TValue}"/> per collection would make each entry a dependent handle.
    /// The garbage collector promotes one link of a chain of dependent handles per scan of the handle table, so a full
    /// collection takes time quadratic in the chain's length: a WeakMap whose values are its next keys, 20,000 long,
    /// took about 100 seconds. Plain objects and symbols hold their entries in a field instead. Other kinds of object
    /// use one shared table, which is correct but keeps the quadratic cost for chains made only of them.
    /// </para>
    /// </remarks>
    internal sealed class WeakEntries
    {
        private static readonly ConditionalWeakTable<IValue, WeakEntries> others = new();

        private WeakCollectionToken[] tokens = new WeakCollectionToken[1];
        private IValue[] values = new IValue[1];
        private int count;

        /// <summary>The entries a key already holds, if any.</summary>
        internal static WeakEntries? Find(IValue key) => key switch
        {
            ObjectValue holder => holder.WeakCollectionEntries,
            SymbolValue holder => holder.WeakCollectionEntries,
            _ => others.TryGetValue(key, out WeakEntries? entries) ? entries : null,
        };

        /// <summary>The entries of a key, created if it has none.</summary>
        internal static WeakEntries For(IValue key) => key switch
        {
            ObjectValue holder => holder.WeakCollectionEntries ??= new WeakEntries(),
            SymbolValue holder => holder.WeakCollectionEntries ??= new WeakEntries(),
            _ => others.GetValue(key, _ => new WeakEntries()),
        };

        internal bool TryGet(WeakCollectionToken token, out IValue value)
        {
            for (int index = 0; index < count; index++)
            {
                if (ReferenceEquals(tokens[index], token))
                {
                    value = values[index];
                    return true;
                }
            }
            value = UndefinedValue.Instance;
            return false;
        }

        internal void Set(WeakCollectionToken token, IValue value)
        {
            for (int index = 0; index < count; index++)
            {
                if (ReferenceEquals(tokens[index], token))
                {
                    values[index] = value;
                    return;
                }
            }
            RemoveDead();
            if (count == tokens.Length)
            {
                Array.Resize(ref tokens, count * 2);
                Array.Resize(ref values, count * 2);
            }
            tokens[count] = token;
            values[count] = value;
            count++;
        }

        internal bool Remove(WeakCollectionToken token)
        {
            for (int index = 0; index < count; index++)
            {
                if (ReferenceEquals(tokens[index], token))
                {
                    RemoveAt(index);
                    return true;
                }
            }
            return false;
        }

        private void RemoveDead()
        {
            for (int index = count - 1; index >= 0; index--)
                if (tokens[index].Dead) RemoveAt(index);
        }

        private void RemoveAt(int index)
        {
            count--;
            tokens[index] = tokens[count];
            values[index] = values[count];
            tokens[count] = null!;
            values[count] = null!;
        }
    }
}

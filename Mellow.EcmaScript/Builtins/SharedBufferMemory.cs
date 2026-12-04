namespace Mellow.EcmaScript.Builtins;

internal sealed class SharedBufferMemory
{
    private const int PageSize = 4096;
    private const int WordSize = sizeof(long);
    private long[][] pages = [];
    private int byteLength;

    internal SharedBufferMemory(int length) => Grow(length);

    internal int ByteLength => Volatile.Read(ref byteLength);

    // Only growth replaces the page table. The pages containing published bytes
    // stay in place, so an atomic operation can continue while the buffer grows.
    internal void Grow(int length)
    {
        int count = (int)(((long)length + PageSize - 1) / PageSize);
        if (count > pages.Length)
        {
            long[][] expanded = new long[count][];
            pages.CopyTo(expanded, 0);
            for (int index = pages.Length; index < count; index++)
                expanded[index] = new long[PageSize / WordSize];
            Volatile.Write(ref pages, expanded);
        }
        Volatile.Write(ref byteLength, length);
    }

    // Aligned integer accesses fit inside one word. Updating a field with CAS
    // also coordinates with overlapping accesses of any other integer width.
    internal ulong ReadBits(int offset, int size)
    {
        ulong word = (ulong)Interlocked.CompareExchange(ref Word(offset), 0, 0);
        return (word >> Shift(offset)) & Mask(size);
    }

    internal ulong UpdateBits(int offset, int size, Func<ulong, ulong> update)
    {
        ref long location = ref Word(offset);
        int shift = Shift(offset);
        ulong mask = Mask(size);
        long observed = Interlocked.CompareExchange(ref location, 0, 0);
        while (true)
        {
            ulong word = (ulong)observed;
            ulong previous = (word >> shift) & mask;
            ulong replacement = (word & ~(mask << shift)) | ((update(previous) & mask) << shift);
            long actual = Interlocked.CompareExchange(ref location, (long)replacement, observed);
            if (actual == observed) return previous;
            observed = actual;
        }
    }

    internal void CopyTo(int offset, Span<byte> destination)
    {
        while (!destination.IsEmpty)
        {
            int count = Math.Min(WordSize - offset % WordSize, destination.Length);
            ulong bits = ReadBits(offset, count);
            for (int index = 0; index < count; index++) destination[index] = (byte)(bits >> (index * 8));
            destination = destination[count..];
            offset += count;
        }
    }

    internal void CopyFrom(int offset, ReadOnlySpan<byte> source)
    {
        while (!source.IsEmpty)
        {
            int count = Math.Min(WordSize - offset % WordSize, source.Length);
            ulong bits = 0;
            for (int index = 0; index < count; index++) bits |= (ulong)source[index] << (index * 8);
            UpdateBits(offset, count, _ => bits);
            source = source[count..];
            offset += count;
        }
    }

    private ref long Word(int offset) =>
        ref Volatile.Read(ref pages)[offset / PageSize][offset % PageSize / WordSize];

    private static int Shift(int offset) => offset % WordSize * 8;
    private static ulong Mask(int size) => ulong.MaxValue >> ((WordSize - size) * 8);
}

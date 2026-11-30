using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Utility
{
    public static class Caster
    {
        // Shared by every parse, which may run on different threads.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, ICaster> casters = new();

        public static ICaster GetCaster(Type type) =>
            casters.GetOrAdd(type, type => (ICaster)Activator.CreateInstance(typeof(Caster<>).MakeGenericType(type))!);

        public static object Cast(Type type, object obj) => GetCaster(type).Cast(obj);

        public static object CastEnumerable(Type type, IEnumerable source) => GetCaster(type).CastEnumerable(source);
    }

    public class Caster<T> : ICaster
    {
        public T Cast(object obj) => (T)obj;
        public IEnumerable<T> CastEnumerable(IEnumerable source) => source.Cast<T>(); 

        object ICaster.Cast(object obj) => Cast(obj)!;
        object ICaster.CastEnumerable(IEnumerable source) => CastEnumerable(source);
    }
}

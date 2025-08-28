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
        private static readonly Dictionary<Type, ICaster> casters = new Dictionary<Type, ICaster>();

        public static ICaster GetCaster(Type type)
        {
            if (!casters.TryGetValue(type, out ICaster? caster))
            {
                Type casterType = typeof(Caster<>).MakeGenericType(type);
                caster = (ICaster)Activator.CreateInstance(casterType)!;
                casters.Add(type, caster);
            }

            return caster;
        }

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

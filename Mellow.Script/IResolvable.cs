using Mellow.Script.Values;

namespace Mellow.Script
{
    public interface IResolvable
    {
        IValue Resolve(IValue context);
    }
}

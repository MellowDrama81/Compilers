using Mellow.Script.Values;

namespace Mellow.Script
{
    public interface IResolvable : ISourceNode
    {
        IValue Resolve(Context context);
    }
}

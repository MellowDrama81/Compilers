using System.Numerics;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal static class StandardsMath
{
    internal static double Power(double value, double exponent) =>
        double.IsNaN(exponent) || Math.Abs(value) == 1 && double.IsInfinity(exponent) ? double.NaN : Math.Pow(value, exponent);

    internal static double Hypot(IEnumerable<double> arguments)
    {
        double[] magnitudes = arguments.Select(Math.Abs).ToArray();
        if (magnitudes.Contains(double.PositiveInfinity)) return double.PositiveInfinity;
        if (magnitudes.Any(double.IsNaN)) return double.NaN;
        double scale = magnitudes.Length == 0 ? 0 : magnitudes.Max();
        if (scale == 0) return 0;
        double sum = 0, correction = 0;
        foreach (double magnitude in magnitudes)
        {
            double scaled = magnitude / scale;
            double term = scaled * scaled - correction;
            double next = sum + term;
            correction = (next - sum) - term;
            sum = next;
        }
        return scale * Math.Sqrt(sum);
    }

    internal static double LogOnePlus(double value)
    {
        double sum = 1 + value;
        if (sum == 1) return value;
        if (sum <= 0 || !double.IsFinite(sum)) return Math.Log(sum);
        return Math.Log(sum) - ((sum - 1) - value) / sum;
    }

    internal static double ExpMinusOne(double value)
    {
        double power = Math.Exp(value);
        if (power == 1) return value;
        return Math.Abs(value) < 0.5 ? (power - 1) * (value / Math.Log(power)) : power - 1;
    }

    internal static IValue SumPrecise(IValue source)
    {
        IteratorRecord iterator = IteratorRecord.Open(source);
        BigInteger units = BigInteger.Zero;
        bool minusZero = true, positiveInfinity = false, negativeInfinity = false, nan = false;
        for (long count = 0; iterator.TryStep(out IValue item); count++)
        {
            if (count >= Operations.MaxExactInteger - 1 || item is not (NumberValue or IntegerValue))
            {
                ScriptException error = count >= Operations.MaxExactInteger - 1
                    ? EnvironmentRecord.Error("RangeError", "Too many numbers to sum")
                    : EnvironmentRecord.Error("TypeError", "Math.sumPrecise requires numbers");
                iterator.CloseAfterThrow();
                throw error;
            }
            double number = item.AsDouble();
            if (double.IsNaN(number)) nan = true;
            else if (double.IsPositiveInfinity(number)) positiveInfinity = true;
            else if (double.IsNegativeInfinity(number)) negativeInfinity = true;
            else if (number != 0)
            {
                units += NumberValue.ExactBinaryUnits(number);
                minusZero = false;
            }
            else if (!double.IsNegative(number)) minusZero = false;
        }

        if (nan || positiveInfinity && negativeInfinity) return new NumberValue(double.NaN);
        if (positiveInfinity) return new NumberValue(double.PositiveInfinity);
        if (negativeInfinity) return new NumberValue(double.NegativeInfinity);
        return Operations.FromDouble(minusZero ? -0.0 : NumberValue.FromBinaryUnits(units));
    }
}

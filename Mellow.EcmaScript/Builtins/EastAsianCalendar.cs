using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

/// <summary>Calculates Chinese and Dangi dates outside the platform's calendar tables.</summary>
internal static class EastAsianCalendar
{
    private const double UnixEpoch = 2440587.5;
    private const double J2000 = 2451545;
    private const double NewMoonEpoch = 2451550.09765;
    private const double SynodicMonth = 29.530588853;

    internal static (long Year, int Month, int Day, bool LeapMonth) GetDate(double localTime, long civilYear, bool dangi)
    {
        long day = (long)Math.Floor(localTime / DateValue.MsPerDay);
        long suiYear = civilYear;
        long first = SolsticeMonth(suiYear, dangi);
        while (day < MoonDay(first, dangi))
        {
            suiYear--;
            first = SolsticeMonth(suiYear, dangi);
        }
        long nextSui = SolsticeMonth(suiYear + 1, dangi);
        while (day >= MoonDay(nextSui, dangi))
        {
            suiYear++;
            first = nextSui;
            nextSui = SolsticeMonth(suiYear + 1, dangi);
        }
        long? leapLunation = null;
        if (nextSui - first == 13)
        {
            for (long lunation = first + 1; lunation < nextSui; lunation++)
            {
                if (TermBefore(MoonDay(lunation, dangi), dangi) != TermBefore(MoonDay(lunation + 1, dangi), dangi))
                    continue;
                leapLunation = lunation;
                break;
            }
        }
        int month = 11;
        long year = suiYear;
        long start = MoonDay(first, dangi);
        bool leapMonth = false;
        for (long lunation = first + 1; lunation < nextSui; lunation++)
        {
            long next = MoonDay(lunation, dangi);
            if (day < next) break;
            leapMonth = lunation == leapLunation;
            if (!leapMonth)
            {
                month = month % 12 + 1;
                if (month == 1) year++;
            }
            start = next;
        }
        return (year, month, (int)(day - start + 1), leapMonth);
    }

    private static long SolsticeMonth(long year, bool dangi)
    {
        double winter = DateValue.DaysFromCivil(year, 12, 21) + UnixEpoch;
        for (int iteration = 0; iteration < 4; iteration++)
            winter += (270 - SolarLongitude(winter)) / 1.018;
        long solstice = (long)Math.Floor(winter - UnixEpoch + ZoneDays((long)(winter - UnixEpoch), dangi));
        long lunation = (long)Math.Floor((winter - NewMoonEpoch) / SynodicMonth);
        while (MoonDay(lunation, dangi) > solstice) lunation--;
        while (MoonDay(lunation + 1, dangi) <= solstice) lunation++;
        return lunation;
    }

    private static double SolarLongitude(double julianDay)
    {
        double days = julianDay - J2000;
        double anomaly = 357.529 + 0.98560028 * days;
        return Normalize(280.459 + 0.98564736 * days + 1.915 * Sin(anomaly) + 0.020 * Sin(2 * anomaly));
    }

    private static long MoonDay(long lunation, bool dangi)
    {
        // Mean lunation and principal periodic terms from Astronomical Algorithms.
        double centuries = Math.Clamp(lunation / 1236.85, -20, 20);
        double anomaly = 2.5534 + 29.10535670 * lunation;
        double lunar = 201.5643 + 385.81693528 * lunation;
        double latitude = 160.7108 + 390.67050284 * lunation;
        double node = 124.7746 - 1.56375580 * lunation;
        double eccentricity = 1 - 0.002516 * centuries - 0.0000074 * centuries * centuries;
        double correction = -0.40720 * Sin(lunar) + 0.17241 * eccentricity * Sin(anomaly) +
            0.01608 * Sin(2 * lunar) + 0.01039 * Sin(2 * latitude) +
            0.00739 * eccentricity * Sin(lunar - anomaly) - 0.00514 * eccentricity * Sin(lunar + anomaly) +
            0.00208 * eccentricity * eccentricity * Sin(2 * anomaly) - 0.00111 * Sin(lunar - 2 * latitude) -
            0.00057 * Sin(lunar + 2 * latitude) + 0.00056 * eccentricity * Sin(2 * lunar + anomaly) -
            0.00042 * Sin(3 * lunar) + 0.00042 * eccentricity * Sin(anomaly + 2 * latitude) +
            0.00038 * eccentricity * Sin(anomaly - 2 * latitude) - 0.00024 * eccentricity * Sin(2 * lunar - anomaly) -
            0.00017 * Sin(node);
        double mean = NewMoonEpoch - UnixEpoch + SynodicMonth * lunation;
        long year = DateValue.CivilFromDays((long)Math.Floor(mean)).Year;
        double elapsedCenturies = (year - 1820) / 100.0;
        double deltaSeconds = year is >= 1900 and <= 2150
            ? Math.Clamp(64 + 0.6 * (year - 2000), 0, 200) : Math.Clamp(32 * elapsedCenturies * elapsedCenturies - 20, 0, 86400);
        double days = mean + 0.0001337 * centuries * centuries + correction - deltaSeconds / 86400;
        return (long)Math.Floor(days + ZoneDays((long)Math.Floor(days), dangi));
    }

    private static double ZoneDays(long day, bool dangi) =>
        (dangi && day >= DateValue.DaysFromCivil(1912, 1, 1) ? 9 : 8) / 24.0;

    private static int TermBefore(long day, bool dangi) =>
        (int)(SolarLongitude(UnixEpoch + day - ZoneDays(day, dangi) - 1e-7) / 30);

    private static double Sin(double degrees) => Math.Sin(Normalize(degrees) * (Math.PI / 180));
    private static double Normalize(double degrees) => degrees - Math.Floor(degrees / 360) * 360;
}

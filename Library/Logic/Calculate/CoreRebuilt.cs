// REBUILT CORE CALCULATIONS
// Functions the current Library calls that were added upstream after the public
// source of Calculate.cs was withdrawn (Sept 2023). They are rebuilt here from the
// signatures and descriptions in Data/OpenAPIStaticTable.cs, the Vargas tables in
// Logic/Calculate/Vargas.cs, the Pancha Pakshi tables in PanchaPakshi.cs and the
// restored 2023 functions in CoreRestored.cs.
//
// Notes on behaviour that may differ from upstream's private build:
//  - Ayanamsa degree comes from Swiss Ephemeris for the selected Calculate.Ayanamsa
//    (default RAMAN), instead of the 2023 fixed-precession formula.
//  - GeoLocationToTimezone / AddressToGeoLocation work offline: the timezone is
//    estimated from longitude and address lookup is not available. Pass explicit
//    coordinates and a UTC offset (for example "14:30 25/10/1992 +05:30").
//  - Pancha Pakshi uses the single activity table shipped in PanchaPakshi.cs for
//    both lunar fortnights; birth bird follows the standard Sukla/Krishna mapping.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SwissEphNet;

namespace VedAstro.Library
{
    /// <summary>
    /// Birth-chart yoga calculators. Only the two rules the match report needs are
    /// included here (restored from the 2023 public HoroscopeCalculatorMethods.cs);
    /// the rest of the ~490 yoga rules are not part of this build.
    /// </summary>
    public static partial class CalculateHoroscope
    {
        [HoroscopeCalculator(HoroscopeName.MarsVenusIn7th)]
        public static CalculatorResult MarsVenusIn7th(Time time)
        {
            //When Mars and Venus are in the 7th, the boy or girl concerned will have strong sex instincts
            //and such an individual should be mated to one who has similar instincts
            var marsIn7th = Calculate.IsPlanetInHouse(PlanetName.Mars, HouseName.House7, time);
            var venusIn7th = Calculate.IsPlanetInHouse(PlanetName.Venus, HouseName.House7, time);
            var occuring = marsIn7th && venusIn7th;
            return CalculatorResult.New(occuring, new[] { HouseName.House7 }, new[] { PlanetName.Mars, PlanetName.Venus }, time);
        }

        [HoroscopeCalculator(HoroscopeName.MercuryOrJupiterIn7th)]
        public static CalculatorResult MercuryOrJupiterIn7th(Time time)
        {
            // Mercury or Jupiter in the 7th, makes one under-sexed.
            // And such an individual should not be mated to a person with strong sex instincts.
            var mercuryIn7th = Calculate.IsPlanetInHouse(PlanetName.Mercury, HouseName.House7, time);
            var jupiterIn7th = Calculate.IsPlanetInHouse(PlanetName.Jupiter, HouseName.House7, time);
            var occuring = mercuryIn7th || jupiterIn7th;
            return new() { Occuring = occuring };
        }
    }

    public static partial class Calculate
    {
        // ─────────────────────────── SETTINGS ───────────────────────────

        /// <summary>
        /// Swiss Ephemeris sidereal mode used for all nirayana calculations.
        /// Set before calculating, e.g. Calculate.Ayanamsa = (int)Library.Ayanamsa.LAHIRI
        /// </summary>
        public static int Ayanamsa { get; set; } = (int)Library.Ayanamsa.RAMAN;

        /// <summary>
        /// Days in a solar year used for dasa period lengths (RAMAN uses 360).
        /// </summary>
        public static double SolarYearTimeSpan { get; set; } = 365.2425;

        /// <summary>
        /// When true, Rahu/Ketu use the mean lunar node, otherwise the true node.
        /// </summary>
        public static bool UseMeanRahuKetu { get; set; } = true;

        // ─────────────────────────── TIME ───────────────────────────

        /// <summary>
        /// The distance between the Hindu First Point and the Vernal Equinox (Ayanamsa)
        /// for the currently selected Calculate.Ayanamsa system.
        /// </summary>
        public static Angle AyanamsaDegree(Time time)
        {
            return CacheManager.GetCache(new CacheKey(nameof(AyanamsaDegree), time, Ayanamsa), _ayanamsaDegree);

            Angle _ayanamsaDegree()
            {
                var swissEph = new SwissEph();
                swissEph.swe_set_sid_mode(Ayanamsa, 0, 0);
                var julianUt = TimeToJulianUniversalTime(time);
                var degrees = swissEph.swe_get_ayanamsa_ut(julianUt);
                return Angle.FromDegrees(degrees);
            }
        }

        /// <summary>
        /// Convert longitude to LMT offset, input longitude range -180 to 180.
        /// Rounded to whole minutes because DateTimeOffset requires it.
        /// </summary>
        public static TimeSpan LongitudeToLMTOffset(double longitudeDeg)
        {
            var attempts = 0;
            while (!(longitudeDeg >= -180 && longitudeDeg <= 180) && attempts < 3)
            {
                //same auto-correct as 2023 code: 48401 is assumed to be 48.401
                longitudeDeg /= 1000;
                attempts++;
            }

            if (!(longitudeDeg >= -180 && longitudeDeg <= 180))
            {
                LibLogger.Debug($"Longitude out of range : {longitudeDeg}");
                return TimeSpan.Zero;
            }

            var offsetMinutes = Math.Round(TimeSpan.FromHours(longitudeDeg / 15.0).TotalMinutes);
            return TimeSpan.FromMinutes(offsetMinutes);
        }

        /// <summary>
        /// Converts Local Mean Time to standard time at the given offset.
        /// </summary>
        public static DateTimeOffset LmtToStd(LocalMeanTime lmtDateTime, TimeSpan stdOffset)
        {
            var lmtOffset = LongitudeToLMTOffset(lmtDateTime.Longitude);
            var lmt = new DateTimeOffset(DateTime.SpecifyKind(lmtDateTime.Date, DateTimeKind.Unspecified), lmtOffset);
            return lmt.ToOffset(stdOffset);
        }

        /// <summary>
        /// Julian day in Universal Time, as consumed by Swiss Ephemeris.
        /// </summary>
        public static double TimeToJulianUniversalTime(Time time)
        {
            var utc = time.GetStdDateTimeOffset().ToUniversalTime();
            var hours = utc.Hour + (utc.Minute / 60.0) + (utc.Second / 3600.0);
            var swissEph = new SwissEph();
            return swissEph.swe_julday(utc.Year, utc.Month, utc.Day, hours, SwissEph.SE_GREG_CAL);
        }

        /// <summary>
        /// Gets the ephemeris time that is consumed by Swiss Ephemeris.
        /// Converts normal time to Ephemeris time shown as a number.
        /// </summary>
        public static double TimeToJulianEphemerisTime(Time time)
        {
            var julianUt = TimeToJulianUniversalTime(time);
            var swissEph = new SwissEph();
            return julianUt + swissEph.swe_deltat(julianUt);
        }

        // ─────────────────────────── SIGNS ───────────────────────────

        /// <summary>
        /// Get zodiac sign planet is in. D1
        /// </summary>
        public static ZodiacSign PlanetRasiD1Sign(PlanetName planetName, Time time) => PlanetSignName(planetName, time);

        /// <summary>
        /// Given a planet name will return list of signs that the planet rules.
        /// </summary>
        public static List<ZodiacName> ZodiacSignsOwnedByPlanet(PlanetName planetName)
        {
            if (planetName == PlanetName.Sun) return new() { ZodiacName.Leo };
            if (planetName == PlanetName.Moon) return new() { ZodiacName.Cancer };
            if (planetName == PlanetName.Mars) return new() { ZodiacName.Aries, ZodiacName.Scorpio };
            if (planetName == PlanetName.Mercury) return new() { ZodiacName.Gemini, ZodiacName.Virgo };
            if (planetName == PlanetName.Jupiter) return new() { ZodiacName.Sagittarius, ZodiacName.Pisces };
            if (planetName == PlanetName.Venus) return new() { ZodiacName.Taurus, ZodiacName.Libra };
            if (planetName == PlanetName.Saturn) return new() { ZodiacName.Capricorn, ZodiacName.Aquarius };
            //Rahu & Ketu own no signs in the Parashari scheme used by this library
            return new();
        }

        /// <summary>
        /// Gets the zodiac sign at middle longitude of the house with degrees data (Bhava Chalit).
        /// </summary>
        public static ZodiacSign HouseZodiacSign(HouseName houseNumber, Time time)
        {
            var middle = HouseLongitude(houseNumber, time).GetMiddleLongitude();
            return ZodiacSignAtLongitude(middle);
        }

        /// <summary>
        /// Gets zodiac sign for a given house counted from lagna (whole sign),
        /// carrying the lagna's degrees in sign.
        /// </summary>
        public static ZodiacSign HouseRasiSign(HouseName houseNumber, Time time)
        {
            var lagna = HouseZodiacSign(HouseName.House1, time);
            var sign = HouseSignName(houseNumber, time);
            return new ZodiacSign(sign, lagna.GetDegreesInSign());
        }

        public static Dictionary<HouseName, ZodiacSign> AllHouseZodiacSigns(Time time) =>
            Library.House.AllHouses.ToDictionary(h => h, h => HouseZodiacSign(h, time));

        public static Dictionary<HouseName, ZodiacSign> AllHouseRasiSigns(Time time) =>
            Library.House.AllHouses.ToDictionary(h => h, h => HouseRasiSign(h, time));

        public static Dictionary<PlanetName, ZodiacSign> AllPlanetRasiSigns(Time time) =>
            PlanetName.All9Planets.ToDictionary(p => p, p => PlanetRasiD1Sign(p, time));

        /// <summary>
        /// Gets list of all planets and the zodiac signs they are in based on house longitudes.
        /// Each planet takes the sign at the middle of the bhava it falls in.
        /// </summary>
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetSignsBasedOnHouseLongitudes(Time time) =>
            PlanetName.All9Planets.ToDictionary(p => p, p => HouseZodiacSign(HousePlanetOccupiesBasedOnLongitudes(p, time), time));

        // ─────────────────────────── DIVISIONAL CHARTS ───────────────────────────

        /// <summary>
        /// Degrees within the divisional sign: degrees in sign multiplied by the
        /// division number, wrapped to 0-30.
        /// </summary>
        public static Angle DivisionalLongitude(double totalDegrees, int divisionalNo)
        {
            var degreesInSign = totalDegrees % 30.0;
            var divisional = (degreesInSign * divisionalNo) % 30.0;
            return Angle.FromDegrees(divisional);
        }

        /// <summary>
        /// Parashara's Trimshamsha (D30): unequal 5/5/8/7/5 degree portions ruled by
        /// Mars, Saturn, Jupiter, Mercury, Venus (reversed for even signs).
        /// </summary>
        private static ZodiacSign TrimshamshaFromSign(ZodiacSign rasi)
        {
            var deg = rasi.GetDegreesInSign().TotalDegrees;
            var isOdd = ((int)rasi.GetSignName()) % 2 == 1;
            ZodiacName name;
            if (isOdd)
            {
                name = deg < 5 ? ZodiacName.Aries
                     : deg < 10 ? ZodiacName.Aquarius
                     : deg < 18 ? ZodiacName.Sagittarius
                     : deg < 25 ? ZodiacName.Gemini
                     : ZodiacName.Libra;
            }
            else
            {
                name = deg < 5 ? ZodiacName.Taurus
                     : deg < 12 ? ZodiacName.Virgo
                     : deg < 20 ? ZodiacName.Pisces
                     : deg < 25 ? ZodiacName.Capricorn
                     : ZodiacName.Scorpio;
            }
            return new ZodiacSign(name, DivisionalLongitude(deg, 30));
        }

        private static ZodiacSign Varga(ZodiacSign rasi, int division)
        {
            switch (division)
            {
                case 1: return rasi;
                case 2: return Vargas.VargasCoreCalculator(rasi, Vargas.HoraTable, 2);
                case 3: return Vargas.VargasCoreCalculator(rasi, Vargas.DrekkanaTable, 3);
                case 4: return Vargas.VargasCoreCalculator(rasi, Vargas.ChaturthamshaTable, 4);
                case 7: return Vargas.VargasCoreCalculator(rasi, Vargas.SaptamshaTable, 7);
                case 9: return Vargas.VargasCoreCalculator(rasi, Vargas.NavamshaTable, 9);
                case 10: return Vargas.VargasCoreCalculator(rasi, Vargas.DashamamshaTable, 10);
                case 12: return Vargas.VargasCoreCalculator(rasi, Vargas.DwadashamshaTable, 12);
                case 16: return Vargas.VargasCoreCalculator(rasi, Vargas.ShodashamshaTable, 16);
                case 20: return Vargas.VargasCoreCalculator(rasi, Vargas.VimshamshaTable, 20);
                case 24: return Vargas.VargasCoreCalculator(rasi, Vargas.ChaturvimshamshaTable, 24);
                case 27: return Vargas.VargasCoreCalculator(rasi, Vargas.BhamshaTable, 27);
                case 30: return TrimshamshaFromSign(rasi);
                case 40: return Vargas.VargasCoreCalculator(rasi, Vargas.KhavedamshaTable, 40);
                case 45: return Vargas.VargasCoreCalculator(rasi, Vargas.AkshavedamshaTable, 45);
                case 60: return Vargas.VargasCoreCalculator(rasi, Vargas.ShashtyamshaTable, 60);
                default: throw new ArgumentOutOfRangeException(nameof(division), $"Unsupported varga D{division}");
            }
        }

        private static ZodiacSign PlanetVarga(PlanetName planet, Time time, int division) =>
            CacheManager.GetCache(new CacheKey("PlanetVarga" + division, time, planet), () => Varga(PlanetRasiD1Sign(planet, time), division));

        private static ZodiacSign HouseVarga(HouseName house, Time time, int division) =>
            CacheManager.GetCache(new CacheKey("HouseVarga" + division, time, house), () => Varga(HouseZodiacSign(house, time), division));

        private static Dictionary<PlanetName, ZodiacSign> AllPlanetVarga(Time time, int division) =>
            PlanetName.All9Planets.ToDictionary(p => p, p => PlanetVarga(p, time, division));

        private static Dictionary<HouseName, ZodiacSign> AllHouseVarga(Time time, int division) =>
            Library.House.AllHouses.ToDictionary(h => h, h => HouseVarga(h, time, division));

        //planets, single
        public static ZodiacSign PlanetHoraD2Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 2);
        public static ZodiacSign PlanetDrekkanaD3Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 3);
        public static ZodiacSign PlanetChaturthamshaD4Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 4);
        public static ZodiacSign PlanetSaptamshaD7Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 7);
        public static ZodiacSign PlanetNavamshaD9Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 9);
        public static ZodiacSign PlanetDashamamshaD10Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 10);
        public static ZodiacSign PlanetDwadashamshaD12Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 12);
        public static ZodiacSign PlanetShodashamshaD16Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 16);
        public static ZodiacSign PlanetVimshamshaD20Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 20);
        public static ZodiacSign PlanetChaturvimshamshaD24Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 24);
        public static ZodiacSign PlanetBhamshaD27Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 27);
        public static ZodiacSign PlanetTrimshamshaD30Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 30);
        public static ZodiacSign PlanetKhavedamshaD40Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 40);
        public static ZodiacSign PlanetAkshavedamshaD45Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 45);
        public static ZodiacSign PlanetShashtyamshaD60Sign(PlanetName planetName, Time time) => PlanetVarga(planetName, time, 60);

        //planets, all
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetHoraSign(Time time) => AllPlanetVarga(time, 2);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetDrekkanaSign(Time time) => AllPlanetVarga(time, 3);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetChaturthamsaSign(Time time) => AllPlanetVarga(time, 4);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetSaptamshaSign(Time time) => AllPlanetVarga(time, 7);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetNavamshaSign(Time time) => AllPlanetVarga(time, 9);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetDashamamshaSign(Time time) => AllPlanetVarga(time, 10);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetDwadashamshaSign(Time time) => AllPlanetVarga(time, 12);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetShodashamshaSign(Time time) => AllPlanetVarga(time, 16);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetVimshamshaSign(Time time) => AllPlanetVarga(time, 20);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetChaturvimshamshaSign(Time time) => AllPlanetVarga(time, 24);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetBhamshaSign(Time time) => AllPlanetVarga(time, 27);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetTrimshamshaSign(Time time) => AllPlanetVarga(time, 30);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetKhavedamshaSign(Time time) => AllPlanetVarga(time, 40);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetAkshavedamshaSign(Time time) => AllPlanetVarga(time, 45);
        public static Dictionary<PlanetName, ZodiacSign> AllPlanetShashtyamshaSign(Time time) => AllPlanetVarga(time, 60);

        //houses, single (sign at middle longitude of the house)
        public static ZodiacSign HouseHoraD2Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 2);
        public static ZodiacSign HouseDrekkanaD3Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 3);
        public static ZodiacSign HouseChaturthamshaD4Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 4);
        public static ZodiacSign HouseSaptamshaD7Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 7);
        public static ZodiacSign HouseNavamshaD9Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 9);
        public static ZodiacSign HouseDashamamshaD10Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 10);
        public static ZodiacSign HouseDwadashamshaD12Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 12);
        public static ZodiacSign HouseShodashamshaD16Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 16);
        public static ZodiacSign HouseVimshamshaD20Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 20);
        public static ZodiacSign HouseChaturvimshamshaD24Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 24);
        public static ZodiacSign HouseBhamshaD27Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 27);
        public static ZodiacSign HouseTrimshamshaD30Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 30);
        public static ZodiacSign HouseKhavedamshaD40Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 40);
        public static ZodiacSign HouseAkshavedamshaD45Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 45);
        public static ZodiacSign HouseShashtyamshaD60Sign(HouseName houseNumber, Time time) => HouseVarga(houseNumber, time, 60);

        //houses, all
        public static Dictionary<HouseName, ZodiacSign> AllHouseHoraSign(Time time) => AllHouseVarga(time, 2);
        public static Dictionary<HouseName, ZodiacSign> AllHouseDrekkanaSign(Time time) => AllHouseVarga(time, 3);
        public static Dictionary<HouseName, ZodiacSign> AllHouseChaturthamsaSign(Time time) => AllHouseVarga(time, 4);
        public static Dictionary<HouseName, ZodiacSign> AllHouseSaptamshaSign(Time time) => AllHouseVarga(time, 7);
        public static Dictionary<HouseName, ZodiacSign> AllHouseNavamshaSign(Time time) => AllHouseVarga(time, 9);
        public static Dictionary<HouseName, ZodiacSign> AllHouseDashamamshaSign(Time time) => AllHouseVarga(time, 10);
        public static Dictionary<HouseName, ZodiacSign> AllHouseDwadashamshaSign(Time time) => AllHouseVarga(time, 12);
        public static Dictionary<HouseName, ZodiacSign> AllHouseShodashamshaSign(Time time) => AllHouseVarga(time, 16);
        public static Dictionary<HouseName, ZodiacSign> AllHouseVimshamshaSign(Time time) => AllHouseVarga(time, 20);
        public static Dictionary<HouseName, ZodiacSign> AllHouseChaturvimshamshaSign(Time time) => AllHouseVarga(time, 24);
        public static Dictionary<HouseName, ZodiacSign> AllHouseBhamshaSign(Time time) => AllHouseVarga(time, 27);
        public static Dictionary<HouseName, ZodiacSign> AllHouseTrimshamshaSign(Time time) => AllHouseVarga(time, 30);
        public static Dictionary<HouseName, ZodiacSign> AllHouseKhavedamshaSign(Time time) => AllHouseVarga(time, 40);
        public static Dictionary<HouseName, ZodiacSign> AllHouseAkshavedamshaSign(Time time) => AllHouseVarga(time, 45);
        public static Dictionary<HouseName, ZodiacSign> AllHouseShashtyamshaSign(Time time) => AllHouseVarga(time, 60);

        // ─────────────────────────── STRENGTH ───────────────────────────

        /// <summary>
        /// Returns all houses sorted by strength, index 0 strongest to 11 weakest.
        /// </summary>
        public static HouseName[] AllHousesOrderedByStrength(Time time) => GetAllHousesOrderedByStrength(time);

        /// <summary>
        /// Minimum Shadbala Pinda in rupas for a planet to be considered powerful
        /// (Sun 5, Moon 6, Mars 5, Mercury 7, Jupiter 6.5, Venus 5.5, Saturn 5).
        /// </summary>
        public static bool IsPlanetStrongInShadbala(PlanetName planet, Time time)
        {
            double required;
            if (planet == PlanetName.Sun) required = 5;
            else if (planet == PlanetName.Moon) required = 6;
            else if (planet == PlanetName.Mars) required = 5;
            else if (planet == PlanetName.Mercury) required = 7;
            else if (planet == PlanetName.Jupiter) required = 6.5;
            else if (planet == PlanetName.Venus) required = 5.5;
            else if (planet == PlanetName.Saturn) required = 5;
            else return false; //no shadbala for Rahu & Ketu

            return PlanetShadbalaPinda(planet, time).ToRupa() >= required;
        }

        private static double SafeShadbalaRupa(PlanetName planet, Time time)
        {
            try { return PlanetShadbalaPinda(planet, time).ToRupa(); }
            catch (Exception) { return 0; }
        }

        /// <summary>
        /// Given a list of planets will pick out the strongest planet based on Shadbala.
        /// </summary>
        public static PlanetName PickOutStrongestPlanet(List<PlanetName> relatedPlanets, Time birthTime)
        {
            if (relatedPlanets == null || relatedPlanets.Count == 0) { return PlanetName.Empty; }
            return relatedPlanets.OrderByDescending(p => SafeShadbalaRupa(p, birthTime)).First();
        }

        /// <summary>
        /// Converts the planet's strength into a value over hundred, with max/min set
        /// by the strongest and weakest of the 7 planets.
        /// </summary>
        public static double PlanetPowerPercentage(PlanetName inputPlanet, Time time)
        {
            var all = PlanetName.All7Planets.ToDictionary(p => p, p => SafeShadbalaRupa(p, time));
            var max = all.Values.Max();
            var min = all.Values.Min();
            var value = all.TryGetValue(inputPlanet, out var v) ? v : SafeShadbalaRupa(inputPlanet, time);
            if (Math.Abs(max - min) < 1e-9) { return 100; }
            return Math.Round((value - min) / (max - min) * 100, 2);
        }

        /// <summary>
        /// Used for judging dasa good or bad, output range -5 to 5.
        /// Ishta Phala = sqrt(Uchcha Bala x Cheshta Bala),
        /// Kashta Phala = sqrt((60 - Uchcha) x (60 - Cheshta)), both 0-60 virupas.
        /// Score = (Ishta - Kashta) / 12.
        /// </summary>
        public static double PlanetIshtaKashtaScoreDegree(PlanetName planet, Time birthTime)
        {
            if (planet == PlanetName.Rahu || planet == PlanetName.Ketu) { return 0; }
            var uchcha = Math.Clamp(PlanetOchchaBala(planet, birthTime).ToDouble(), 0, 60);
            var cheshta = Math.Clamp(PlanetChestaBala(planet, birthTime, includeSunMoon: true).ToDouble(), 0, 60);
            var ishta = Math.Sqrt(uchcha * cheshta);
            var kashta = Math.Sqrt((60 - uchcha) * (60 - cheshta));
            return Math.Round((ishta - kashta) / 12.0, 2);
        }

        // ─────────────────────────── ASHTAKAVARGA ───────────────────────────

        /// <summary>
        /// Bhinnashtakavarga charts for the 7 planets.
        /// </summary>
        public static Bhinnashtakavarga BhinnashtakavargaChart(Time birthTime)
        {
            var returnVal = new Bhinnashtakavarga();
            foreach (var planet in PlanetName.All7Planets)
            {
                returnVal[planet] = Ashtakavarga.BhinnashtakavargaChartForPlanet(planet, birthTime);
            }
            return returnVal;
        }

        // ─────────────────────────── KUTA ───────────────────────────

        /// <summary>
        /// Given a constellation will give animal with sex used for yoni kuta.
        /// </summary>
        public static ConstellationAnimal YoniKutaAnimalFromConstellation(ConstellationName sign) => YoniKutaAnimal(sign);

        // ─────────────────────────── PANCHA PAKSHI ───────────────────────────

        /// <summary>
        /// The 5 yamas of day (sunrise to sunset) and 5 of night (sunset to next sunrise)
        /// each 1/5 of the interval. Returns the yama the input time falls in.
        /// </summary>
        public static BirthYama BirthYama(Time inputTime)
        {
            var sunrise = SunriseTime(inputTime);
            var sunset = SunsetTime(inputTime);
            var t = inputTime.GetStdDateTimeOffset();

            Time start, end;
            if (t >= sunrise.GetStdDateTimeOffset() && t < sunset.GetStdDateTimeOffset())
            {
                start = sunrise; end = sunset;
            }
            else if (t >= sunset.GetStdDateTimeOffset())
            {
                start = sunset; end = SunriseTime(inputTime.AddHours(24));
            }
            else
            {
                start = SunsetTime(inputTime.SubtractHours(24)); end = sunrise;
            }

            var totalHours = (end.GetStdDateTimeOffset() - start.GetStdDateTimeOffset()).TotalHours;
            var yamaHours = totalHours / 5.0;
            var elapsed = (t - start.GetStdDateTimeOffset()).TotalHours;
            var count = Math.Clamp((int)Math.Floor(elapsed / yamaHours) + 1, 1, 5);
            var yamaStart = start.AddHours(yamaHours * (count - 1));
            var yamaEnd = start.AddHours(yamaHours * count);
            return new BirthYama(count, yamaStart, yamaEnd);
        }

        /// <summary>
        /// Birth bird from the Moon's nakshatra and paksha at birth.
        /// Sukla: 1-5 Vulture, 6-11 Owl, 12-16 Crow, 17-21 Cock, 22-27 Peacock.
        /// Krishna: 1-5 Peacock, 6-11 Cock, 12-16 Crow, 17-21 Owl, 22-27 Vulture.
        /// </summary>
        public static BirdName BirthBird(Time birthTime)
        {
            var star = MoonConstellation(birthTime).GetConstellationNumber();
            var isSukla = LunarDay(birthTime).GetPaksha() == "Sukla";
            int group = star <= 5 ? 0 : star <= 11 ? 1 : star <= 16 ? 2 : star <= 21 ? 3 : 4;
            var sukla = new[] { BirdName.Vulture, BirdName.Owl, BirdName.Crow, BirdName.Cock, BirdName.Peacock };
            var krishna = new[] { BirdName.Peacock, BirdName.Cock, BirdName.Crow, BirdName.Owl, BirdName.Vulture };
            return isSukla ? sukla[group] : krishna[group];
        }

        /// <summary>
        /// Main activity of the native's birth bird at the check time (Pancha Pakshi).
        /// </summary>
        public static BirdActivity MainActivity(Time birthTime, Time checkTime)
        {
            var bird = BirthBird(birthTime);
            var yama = BirthYama(checkTime);
            var sunrise = SunriseTime(checkTime).GetStdDateTimeOffset();
            var sunset = SunsetTime(checkTime).GetStdDateTimeOffset();
            var t = checkTime.GetStdDateTimeOffset();
            var timeOfDay = (t >= sunrise && t < sunset) ? PanchaPakshi.TimeOfDay.Day : PanchaPakshi.TimeOfDay.Night;
            var weekday = DayOfWeek(checkTime);
            return PanchaPakshi.TableData[timeOfDay][weekday][yama.YamaCount][bird];
        }

        // ─────────────────────────── LOCATION ───────────────────────────

        /// <summary>
        /// OFFLINE: returns an approximate standard offset from longitude (nearest 30 min).
        /// The upstream version called paid timezone services. Supply an explicit offset
        /// in the time string for accurate results (daylight saving is not handled here).
        /// </summary>
        public static Task<string> GeoLocationToTimezone(GeoLocation geoLocation, DateTimeOffset timeAtLocation)
        {
            var hours = Math.Round(geoLocation.Longitude() / 15.0 * 2, MidpointRounding.AwayFromZero) / 2.0;
            var span = TimeSpan.FromHours(hours);
            var sign = span < TimeSpan.Zero ? "-" : "+";
            var text = $"{sign}{Math.Abs(span.Hours):D2}:{Math.Abs(span.Minutes):D2}";
            LibLogger.Debug($"GeoLocationToTimezone offline estimate {text} for {geoLocation}");
            return Task.FromResult(text);
        }

        /// <summary>
        /// OFFLINE: address search needs an online geocoder, which is not part of this
        /// build. Returns GeoLocation.Empty; pass coordinates instead.
        /// </summary>
        public static GeoLocation AddressToGeoLocation(string address)
        {
            LibLogger.Debug($"AddressToGeoLocation not available offline for '{address}', use coordinates");
            return GeoLocation.Empty;
        }
    }
}

using System;
using System.Collections.Generic;
using NewEra2.Books;
using NewEra2.KingdomManagement;

namespace NewEra2.Core
{
    internal struct CultureKingdomSlice
    {
        public Kingdom Kingdom;
        public int Population;
        public int Libraries;
    }

    internal sealed class CultureAnnualMetrics
    {
        public int Windmills;
        public int Mines;
        public int Docks;
        public int Libraries;
        public int Halls;
        public int Barracks;
        public int CivicBuildings;
        public int ExtantLocalVolumes;

        public int StoredFood;
        public int StoredFish;
        public int StoredStone;
        public int StoredWood;
        public int StoredMetals;

        public int UnionRegularDevCount;
        public bool AnyKingdomLibrary;
        public readonly List<CultureKingdomSlice> Kingdoms = new List<CultureKingdomSlice>(4);
        public readonly HashSet<string> UnionRegularDevScratch = new HashSet<string>(StringComparer.Ordinal);

        public void Reset()
        {
            Windmills = 0;
            Mines = 0;
            Docks = 0;
            Libraries = 0;
            Halls = 0;
            Barracks = 0;
            CivicBuildings = 0;
            ExtantLocalVolumes = 0;
            StoredFood = 0;
            StoredFish = 0;
            StoredStone = 0;
            StoredWood = 0;
            StoredMetals = 0;
            UnionRegularDevCount = 0;
            AnyKingdomLibrary = false;
            Kingdoms.Clear();
            UnionRegularDevScratch.Clear();
        }

        public void AddKingdomCity(Kingdom kingdom, int cityPop, int cityLibs)
        {
            if (kingdom == null || kingdom.isRekt()) return;
            if (cityLibs > 0) AnyKingdomLibrary = true;

            for (int i = 0; i < Kingdoms.Count; i++)
            {
                if (Kingdoms[i].Kingdom == kingdom)
                {
                    var cur = Kingdoms[i];
                    cur.Population += cityPop;
                    cur.Libraries += cityLibs;
                    Kingdoms[i] = cur;
                    return;
                }
            }

            Kingdoms.Add(new CultureKingdomSlice
            {
                Kingdom = kingdom,
                Population = cityPop,
                Libraries = cityLibs
            });
        }
    }

    /// <summary>
    /// Aggregates city buildings, stockpiles, book volume counts, kingdom dominance slices,
    /// and union Kingdom Development coverage in a single O(Cities + Kingdoms) pass during
    /// CivTreeSystem.ProcessYear, avoiding O(Cultures * Cities) repeated world scans.
    /// Falls back cleanly to a single-culture scan when queried ad-hoc outside an annual batch.
    /// </summary>
    internal static class Ne2AnnualWorldCache
    {
        private static bool _batchActive;
        private static readonly Dictionary<long, CultureAnnualMetrics> ByCultureId = new Dictionary<long, CultureAnnualMetrics>(32);
        private static readonly Stack<CultureAnnualMetrics> Pool = new Stack<CultureAnnualMetrics>(32);
        private static readonly CultureAnnualMetrics StandaloneScratch = new CultureAnnualMetrics();

        public static bool IsBatchActive => _batchActive;

        public static void BeginAnnualBatch()
        {
            ReleaseBatchEntries();
            _batchActive = true;

            var mod = ModClass.I;
            var booksApi = mod?.CityBooks;
            var cities = World.world?.cities?.list;
            if (cities != null)
            {
                for (int i = 0; i < cities.Count; i++)
                {
                    var city = cities[i];
                    if (city == null || city.isRekt() || city.culture == null || city.culture.isRekt()) continue;

                    var metrics = GetOrCreateBatchEntry(city.culture.getID());
                    AccumulateCityInto(city, booksApi, metrics);
                }
            }

            var devLib = mod?.KingdomDevLibrary;
            var adminMgr = mod?.KingdomAdminManager;
            if (devLib != null && adminMgr != null && devLib.RegularResearchableCount > 0 && World.world?.kingdoms != null)
            {
                foreach (var kingdom in World.world.kingdoms)
                {
                    if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv() || kingdom.culture == null || kingdom.culture.isRekt())
                        continue;

                    var ks = adminMgr.Get(kingdom);
                    if (ks == null || ks.OwnedDevNodes.Count == 0) continue;

                    var metrics = GetOrCreateBatchEntry(kingdom.culture.getID());
                    foreach (string devId in ks.OwnedDevNodes)
                    {
                        var dn = devLib.Get(devId);
                        if (dn != null && !dn.IsSpecialization && dn.acquisition == KingdomDevAcquisition.Research)
                            metrics.UnionRegularDevScratch.Add(devId);
                    }
                    metrics.UnionRegularDevCount = metrics.UnionRegularDevScratch.Count;
                }
            }
        }

        public static void EndAnnualBatch()
        {
            _batchActive = false;
            ReleaseBatchEntries();
        }

        public static CultureAnnualMetrics GetOrComputeCultureMetrics(Culture culture)
        {
            if (culture == null || culture.isRekt())
            {
                StandaloneScratch.Reset();
                return StandaloneScratch;
            }

            if (_batchActive)
            {
                if (ByCultureId.TryGetValue(culture.getID(), out var cached))
                    return cached;
                return GetOrCreateBatchEntry(culture.getID());
            }

            StandaloneScratch.Reset();
            var mod = ModClass.I;
            var booksApi = mod?.CityBooks;
            var cities = World.world?.cities?.list;
            if (cities != null)
            {
                for (int i = 0; i < cities.Count; i++)
                {
                    var city = cities[i];
                    if (city == null || city.isRekt() || city.culture != culture) continue;
                    AccumulateCityInto(city, booksApi, StandaloneScratch);
                }
            }

            var devLib = mod?.KingdomDevLibrary;
            var adminMgr = mod?.KingdomAdminManager;
            if (devLib != null && adminMgr != null && devLib.RegularResearchableCount > 0 && World.world?.kingdoms != null)
            {
                foreach (var kingdom in World.world.kingdoms)
                {
                    if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv() || kingdom.culture != culture)
                        continue;
                    var ks = adminMgr.Get(kingdom);
                    if (ks == null || ks.OwnedDevNodes.Count == 0) continue;
                    foreach (string devId in ks.OwnedDevNodes)
                    {
                        var dn = devLib.Get(devId);
                        if (dn != null && !dn.IsSpecialization && dn.acquisition == KingdomDevAcquisition.Research)
                            StandaloneScratch.UnionRegularDevScratch.Add(devId);
                    }
                }
                StandaloneScratch.UnionRegularDevCount = StandaloneScratch.UnionRegularDevScratch.Count;
            }

            return StandaloneScratch;
        }

        private static void AccumulateCityInto(City city, ICityBooks booksApi, CultureAnnualMetrics m)
        {
            int cityLibs = 0;
            if (city.buildings != null)
            {
                foreach (var b in city.buildings)
                {
                    if (b == null || b.asset == null || b.isUnderConstruction()) continue;
                    string bt = b.asset.type;
                    switch (bt)
                    {
                        case "type_library":
                            cityLibs++;
                            m.Libraries++;
                            m.CivicBuildings++;
                            break;
                        case "type_hall":
                            m.Halls++;
                            m.CivicBuildings++;
                            break;
                        case "type_temple":
                        case "type_market":
                        case "type_statue":
                            m.CivicBuildings++;
                            break;
                        case "type_windmill":
                            m.Windmills++;
                            break;
                        case "type_mine":
                            m.Mines++;
                            break;
                        case "type_docks":
                            m.Docks++;
                            break;
                        case "type_barracks":
                            m.Barracks++;
                            break;
                    }
                }
            }

            if (city.hasStorages())
            {
                m.StoredFood += city.getResourcesAmount("wheat") + city.getResourcesAmount("bread");
                m.StoredFish += city.getResourcesAmount("fish");
                m.StoredStone += city.getResourcesAmount("stone");
                m.StoredWood += city.getResourcesAmount("wood");
                m.StoredMetals += city.getResourcesAmount("common_metals");
            }

            if (booksApi != null)
                m.ExtantLocalVolumes += booksApi.CountVolumes(city, BookSection.Local);

            if (city.kingdom != null && !city.kingdom.isRekt())
            {
                int cityPop = city.units != null ? city.units.Count : 0;
                m.AddKingdomCity(city.kingdom, cityPop, cityLibs);
            }
        }

        private static CultureAnnualMetrics GetOrCreateBatchEntry(long cultureId)
        {
            if (ByCultureId.TryGetValue(cultureId, out var existing))
                return existing;

            var entry = Pool.Count > 0 ? Pool.Pop() : new CultureAnnualMetrics();
            entry.Reset();
            ByCultureId[cultureId] = entry;
            return entry;
        }

        private static void ReleaseBatchEntries()
        {
            foreach (var pair in ByCultureId)
            {
                pair.Value.Reset();
                Pool.Push(pair.Value);
            }
            ByCultureId.Clear();
        }
    }
}

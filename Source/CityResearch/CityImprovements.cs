using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Books;
using NewEra2.KingdomManagement;

namespace NewEra2.CityResearch
{
    internal sealed class ImprovementProject
    {
        public string[] Supporting;
        public float Progress;
    }

    internal sealed class LocalImprovement
    {
        public int Year;
        public string[] Supporting;
        public float[] Shares;
        public float Bonus;
    }

    public sealed partial class CityTechnologySystem
    {
        internal const int ImprovementThreshold = 8;
        private static readonly string[][] ProductionGroups =
        {
            new[] { "tech_farm_management", "tech_grain_stores", "tech_fishery_management" },
            new[] { "tech_mine_timbering", "tech_ore_yard" }
        };

        private static readonly HashSet<string> TaggedTechnologies = new HashSet<string>(StringComparer.Ordinal)
        {
            "tech_grain_stores", "tech_fishery_management", "tech_ore_yard"
        };

        internal int CountTaggedVolumes(City city)
        {
            var state = GetState(city);
            if (state == null || KingdomAdminSystem.CountLibraries(city) == 0) return 0;
            int revision = _books.GetRevision(city);
            long kingdom = city.kingdom?.getID() ?? -1L;
            if (revision >= 0 && state.BookRevision == revision && state.BookKingdom == kingdom) return state.TaggedVolumes;
            int count = 0;
            foreach (var section in new[] { BookSection.Local, BookSection.Scattered })
            {
                foreach (var book in _books.GetBooks(city, section))
                {
                    if (book.Kind != BookKind.Technology && book.Kind != BookKind.Codex) continue;
                    if (section == BookSection.Scattered && book.Strength <= 0f) continue;
                    foreach (var volume in book.Volumes)
                        if (TaggedTechnologies.Contains(volume.Id)) count++;
                }
            }
            state.BookKingdom = kingdom;
            state.BookRevision = revision;
            state.TaggedVolumes = count;
            return count;
        }

        internal static double ImprovementChance(int taggedVolumes) => Math.Min(0.25d, 0.02d + 0.03d * taggedVolumes);

        private static bool HasMaterial(CityResearchState state, string id) =>
            id != null && state.CompletedResearch.Contains(id) && state.Learned.ContainsKey(id);

        private static bool CanImprove(CityResearchState state, string main, string[] supporting)
        {
            if (state.CompletedResearch.Count < ImprovementThreshold || !HasMaterial(state, main)
                || supporting == null || supporting.Length < 1 || supporting.Length > 2
                || supporting.Length == 2 && supporting[0] == supporting[1]) return false;
            foreach (var group in ProductionGroups)
            {
                if (Array.IndexOf(group, main) < 0) continue;
                foreach (string id in supporting)
                    if (id == main || Array.IndexOf(group, id) < 0 || !HasMaterial(state, id)) return false;
                return true;
            }
            return false;
        }

        internal static List<(string Main, string[] Supporting)> ImprovementOptions(CityResearchState state, HashSet<string> assigned)
        {
            var options = new List<(string, string[])>();
            if (state.CompletedResearch.Count < ImprovementThreshold) return options;
            foreach (var group in ProductionGroups)
            {
                var available = group.Where(id => HasMaterial(state, id)).ToArray();
                if (available.Length < 2) continue;
                foreach (string main in available)
                {
                    if (assigned.Contains(main)) continue;
                    var others = available.Where(id => id != main).OrderBy(id => id, StringComparer.Ordinal).ToArray();
                    foreach (string id in others) options.Add((main, new[] { id }));
                    if (others.Length == 2) options.Add((main, others));
                }
            }
            return options;
        }

        internal bool SetImprovement(City city, int index, string main, string[] supporting)
        {
            var state = GetState(city);
            if (state == null || index < 0 || index >= SlotCount(city, city.units.Count(actor => actor != null && !actor.isRekt()))
                || !CanImprove(state, main, supporting) || state.Slots.Where((slot, position) => position != index).Any(slot => slot?.TechnologyId == main)) return false;
            while (state.Slots.Count <= index) state.Slots.Add(null);
            StartImprovement(state, index, main, supporting.OrderBy(id => id, StringComparer.Ordinal).ToArray(), true);
            state.Save(city);
            return true;
        }

        private static void StartImprovement(CityResearchState state, int index, string main, string[] supporting, bool locked)
        {
            if (!state.ImprovementProjects.TryGetValue(main, out var project) || !project.Supporting.SequenceEqual(supporting))
                state.ImprovementProjects[main] = new ImprovementProject { Supporting = supporting };
            state.Slots[index] = new CityResearchSlot { TechnologyId = main, Locked = locked, IsImprovement = true };
        }

        private bool TryDrawImprovement(City city, CityResearchState state, int index, HashSet<string> assigned, Func<double> roll)
        {
            if (state.CompletedResearch.Count < ImprovementThreshold) return false;
            var mains = new List<string>();
            foreach (var group in ProductionGroups)
            {
                if (group.Count(id => HasMaterial(state, id)) < 2) continue;
                foreach (string id in group)
                {
                    if (assigned.Contains(id) || !HasMaterial(state, id)) continue;
                    if (state.ImprovementProjects.TryGetValue(id, out var project) && !CanImprove(state, id, project.Supporting)) continue;
                    mains.Add(id);
                }
            }
            if (mains.Count == 0 || roll() >= ImprovementChance(CountTaggedVolumes(city))) return false;
            int Pick(int count) => Math.Min(count - 1, (int)(roll() * count));
            string main = mains[Pick(mains.Count)];
            if (state.ImprovementProjects.TryGetValue(main, out var pending))
            {
                StartImprovement(state, index, main, pending.Supporting, false);
            }
            else
            {
                var others = ProductionGroups.First(group => group.Contains(main)).Where(id => id != main && HasMaterial(state, id)).ToArray();
                var supporting = Pick(others.Length) == 0 ? new[] { others[Pick(others.Length)] } : others.OrderBy(id => id, StringComparer.Ordinal).ToArray();
                StartImprovement(state, index, main, supporting, false);
            }
            assigned.Add(main);
            return true;
        }

        internal static double ReplacementChance(float difference) => 1d / (1d + 9d * Math.Exp(-difference / 0.01d));

        private void AdvanceImprovement(City city, CityResearchState state, int index, int year, Actor researcher, Func<double> eurekaRoll, Func<double> roll)
        {
            var slot = state.Slots[index];
            string main = slot.TechnologyId;
            var project = state.ImprovementProjects[main];
            if (!CanImprove(state, main, project.Supporting))
            {
                state.Slots[index] = null;
                return;
            }
            project.Progress += BreakthroughRate(researcher);
            if (project.Progress < 1f && (researcher == null || eurekaRoll() >= EurekaChance(researcher))) return;
            var result = new LocalImprovement
            {
                Year = year,
                Supporting = project.Supporting,
                Shares = new float[project.Supporting.Length]
            };
            for (int position = 0; position < result.Supporting.Length; position++)
            {
                float share = (float)(0.3d + 0.4d * roll());
                result.Shares[position] = share;
                result.Bonus += _library.Get(result.Supporting[position]).LocalEffect * share;
            }
            if (slot.Locked || !state.Improvements.TryGetValue(main, out var prior) || !CanImprove(state, main, prior.Supporting)
                || roll() < ReplacementChance(result.Bonus - prior.Bonus))
            {
                state.Improvements[main] = result;
                if (_books is NativeCityBooks books)
                    books.QueueImprovement(city, ImprovementEdition.Capture(city, main, result), ComputeWriteBookYears(city, _library.Get(main).WriteBookYears));
            }
            state.ImprovementProjects.Remove(main);
            state.Slots[index] = null;
        }

        internal static LocalImprovement ActiveImprovement(CityResearchState state, string id) =>
            state.Improvements.TryGetValue(id, out var result) && CanImprove(state, id, result.Supporting) ? result : null;
    }
}

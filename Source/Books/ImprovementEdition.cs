using System;
using System.Collections.Generic;
using NewEra2.Careers;
using NewEra2.CityResearch;
using Newtonsoft.Json;

namespace NewEra2.Books
{
    internal sealed class ImprovementEdition
    {
        public string CityName { get; }
        public int Year { get; }
        public string Main { get; }
        public IReadOnlyList<string> Supporting { get; }
        public IReadOnlyList<float> Shares { get; }
        public float Bonus { get; }
        public string CareerId { get; }
        public int PracticePercent { get; }

        [JsonConstructor]
        internal ImprovementEdition(string cityName, int year, string main, IEnumerable<string> supporting,
            IEnumerable<float> shares, float bonus, string careerId, int practicePercent)
        {
            CityName = cityName;
            Year = year;
            Main = main;
            Supporting = new List<string>(supporting).AsReadOnly();
            Shares = new List<float>(shares).AsReadOnly();
            Bonus = bonus;
            CareerId = careerId;
            PracticePercent = practicePercent;
        }

        internal static ImprovementEdition Capture(City city, string main, LocalImprovement result)
        {
            string careerId = main switch
            {
                "tech_farm_management" or "tech_grain_stores" => CareerLibrary.FarmerId,
                "tech_fishery_management" => CareerLibrary.FisherId,
                "tech_mine_timbering" or "tech_ore_yard" => CareerLibrary.MinerId,
                _ => throw new ArgumentException("Unknown improvement technology.", nameof(main))
            };
            return new ImprovementEdition(city.name, result.Year, main, result.Supporting, result.Shares,
                result.Bonus, careerId, result.Supporting.Length * 5);
        }

        private static string SkillKey(string careerId) => careerId switch
        {
            CareerLibrary.FarmerId => "ne2_reading_farmer",
            CareerLibrary.FisherId => "ne2_reading_fisher",
            CareerLibrary.MinerId => "ne2_reading_miner",
            _ => null
        };

        internal static int LearnedPercent(Actor reader, string careerId)
        {
            string key = SkillKey(careerId);
            if (key == null || reader?.data == null) return 0;
            reader.data.get(key, out int percent, 0);
            return percent;
        }

        internal void Teach(Actor reader)
        {
            string key = SkillKey(CareerId);
            if (key != null && PracticePercent > LearnedPercent(reader, CareerId))
                reader.data.set(key, PracticePercent);
        }
    }
}

using NeoModLoader.General;

namespace NewEra2.Books
{
    /// <summary>
    /// Registers dedicated BookTypeAsset definitions for Plan 2.1 native Book entities.
    /// writing_rate = 0 and requirement_check = false ensure vanilla citizen random book plots never pick them.
    /// </summary>
    public static class Ne2BookTypes
    {
        public const string TechSingleId = "ne2_tech_book";
        public const string ImprovementId = "ne2_improvement_book";
        public const string CodexId = "ne2_codex_book";
        public const string DevCompendiumId = "ne2_dev_compendium";

        public static void Init()
        {
            var lib = AssetManager.book_types;
            if (lib == null) return;

            Register(lib, ImprovementId, "economy_manual/", "#A8E6AA", 0f, 0f, 0f, 0f, 0f);

            Register(
                lib,
                id: TechSingleId,
                pathIcons: "economy_manual/",
                colorHex: "#74C0FC",
                intelligence: 1f,
                stewardship: 0f,
                diplomacy: 0f,
                experience: 15f,
                happiness: 5f);

            Register(
                lib,
                id: CodexId,
                pathIcons: "mathbook/",
                colorHex: "#FFD43B",
                intelligence: 2f,
                stewardship: 1f,
                diplomacy: 0f,
                experience: 30f,
                happiness: 8f);

            Register(
                lib,
                id: DevCompendiumId,
                pathIcons: "stewardship_manual/",
                colorHex: "#FFA94D",
                intelligence: 1f,
                stewardship: 1f,
                diplomacy: 1f,
                experience: 25f,
                happiness: 5f);
        }

        private static void Register(
            BookTypeLibrary lib,
            string id,
            string pathIcons,
            string colorHex,
            float intelligence,
            float stewardship,
            float diplomacy,
            float experience,
            float happiness)
        {
            if (lib.has(id)) return;

            var asset = new BookTypeAsset
            {
                id = id,
                name_template = "book_name_history",
                path_icons = pathIcons,
                color_text = colorHex,
                writing_rate = 0,
                save_culture = true,
                save_religion = false,
                requirement_check = (_, _) => false
            };

            lib.add(asset);
            if (intelligence != 0f) asset.base_stats["intelligence"] = intelligence;
            if (stewardship != 0f) asset.base_stats["stewardship"] = stewardship;
            if (diplomacy != 0f) asset.base_stats["diplomacy"] = diplomacy;
            if (experience != 0f) asset.base_stats["experience"] = experience;
            if (happiness != 0f) asset.base_stats["happiness"] = happiness;
        }

        public static string ResolveBookTypeId(BookKind kind)
        {
            switch (kind)
            {
                case BookKind.Codex: return CodexId;
                case BookKind.Improvement: return ImprovementId;
                case BookKind.Development: return DevCompendiumId;
                default: return TechSingleId;
            }
        }

        public static string FormatBookTitle(BookKind kind, string groupId, string firstVolumeId, string fallbackId)
        {
            if (kind == BookKind.Codex)
            {
                if (!string.IsNullOrEmpty(groupId) && groupId.StartsWith("codex_", System.StringComparison.Ordinal))
                {
                    string directKey = "ne2_" + groupId + "_name";
                    if (LM.Has(directKey)) return LM.Get(directKey);
                }
                return Localize("ne2_codex_" + groupId + "_name", groupId ?? fallbackId ?? "Codex");
            }
            if (kind == BookKind.Development)
            {
                string pathName = Localize("ne2_kdev_path_" + groupId, groupId ?? fallbackId ?? "Compendium");
                string suffix = Localize("ne2.book.compendium_suffix", "Compendium");
                return $"{pathName} · {suffix}";
            }
            if (!string.IsNullOrEmpty(firstVolumeId))
            {
                return Localize("ne2_tech_" + firstVolumeId + "_name", firstVolumeId);
            }
            return fallbackId ?? "Book";
        }

        internal static string EditionTitle(ImprovementEdition edition) =>
            $"{FormatVolumeTitle(BookKind.Technology, edition.Main)} · {edition.CityName} · {edition.Year}";

        public static string FormatVolumeTitle(BookKind kind, string volumeId)
        {
            if (string.IsNullOrEmpty(volumeId)) return string.Empty;
            if (kind == BookKind.Development)
                return Localize("ne2_kdev_" + volumeId + "_name", volumeId);
            return Localize("ne2_tech_" + volumeId + "_name", volumeId);
        }

        private static string Localize(string key, string fallback) => LM.Has(key) ? LM.Get(key) : fallback;
    }
}

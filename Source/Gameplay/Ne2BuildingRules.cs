namespace NewEra2.Gameplay
{
    /// <summary>
    /// Maps WorldBox 0.51.2 BuildOrder assets and building upgrade steps to New Era 2.0 City Technology permits.
    /// </summary>
    public static class Ne2BuildingRules
    {
        public static string RequiredTechForOrder(BuildOrder order)
        {
            if (order == null) return null;
            switch (order.id)
            {
                case "order_tent": return order.upgrade ? "tech_house_1" : "tech_shelter";
                case "order_house_0": return order.upgrade ? "tech_house_2" : "tech_house_1";
                case "order_house_1": return order.upgrade ? "tech_house_3" : "tech_house_2";
                case "order_house_2": return order.upgrade ? "tech_house_4" : "tech_house_3";
                case "order_house_3": return order.upgrade ? "tech_house_5" : "tech_house_4";
                case "order_house_4": return order.upgrade ? "tech_house_6" : "tech_house_5";
                case "order_house_5": return "tech_house_6";
                case "order_hall_0": return order.upgrade ? "tech_hall_2" : "tech_hall_1";
                case "order_hall_1": return order.upgrade ? "tech_hall_3" : "tech_hall_2";
                case "order_hall_2": return "tech_hall_3";
                case "order_windmill_0": return order.upgrade ? "tech_windmill_2" : "tech_farmland";
                case "order_windmill_1": return "tech_windmill_2";
                case "order_well": return "tech_well";
                case "order_mine": return "tech_mine";
                case "order_docks_0": return order.upgrade ? "tech_port_2" : "tech_port_1";
                case "order_docks_1": return "tech_port_2";
                case "order_barracks": return "tech_barracks";
                case "order_training_dummy": return "tech_training_yard";
                case "order_watch_tower": return "tech_watchtower";
                case "order_statue": return "tech_statue";
                case "order_temple": return "tech_temple";
                case "order_market": return "tech_market";
                case "order_library": return "tech_library";
                default: return null;
            }
        }

        public static string RequiredTechForUpgrade(Building building)
        {
            string id = building?.asset?.id;
            if (string.IsNullOrEmpty(id)) return null;
            if (id.StartsWith("tent_")) return "tech_house_1";
            if (id.StartsWith("house_"))
            {
                if (id.EndsWith("_0")) return "tech_house_2";
                if (id.EndsWith("_1")) return "tech_house_3";
                if (id.EndsWith("_2")) return "tech_house_4";
                if (id.EndsWith("_3")) return "tech_house_5";
                if (id.EndsWith("_4")) return "tech_house_6";
            }
            if (id.StartsWith("hall_"))
            {
                if (id.EndsWith("_0")) return "tech_hall_2";
                if (id.EndsWith("_1")) return "tech_hall_3";
            }
            if (id.StartsWith("windmill_") && id.EndsWith("_0")) return "tech_windmill_2";
            if (id.StartsWith("fishing_docks_")) return "tech_port_2";
            return null;
        }

        public static bool CanUseOrder(BuildOrder order, City city)
        {
            string techId = RequiredTechForOrder(order);
            if (techId == null || city == null) return true;
            var sys = ModClass.I?.CityTechnologySystem;
            return sys == null || sys.HasPermit(city, techId);
        }

        public static bool CanUpgrade(Building building, City city)
        {
            string techId = RequiredTechForUpgrade(building);
            if (techId == null || city == null) return true;
            var sys = ModClass.I?.CityTechnologySystem;
            return sys == null || sys.HasPermit(city, techId);
        }

        public static bool IsStoneHousing(BuildingAsset asset)
        {
            string id = asset?.id;
            return !string.IsNullOrEmpty(id) && id.StartsWith("house_")
                && (id.EndsWith("_2") || id.EndsWith("_3") || id.EndsWith("_4") || id.EndsWith("_5"));
        }

        public static bool IsWoodHousing(BuildingAsset asset)
        {
            string id = asset?.id;
            return !string.IsNullOrEmpty(id) && (id.StartsWith("tent_") || (id.StartsWith("house_") && (id.EndsWith("_0") || id.EndsWith("_1"))));
        }
    }
}

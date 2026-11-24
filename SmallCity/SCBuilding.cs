using Game.Buildings;
using Game.Citizens;
using Game.Prefabs;
using Unity.Entities;
using Unity.Mathematics;

namespace BitulaMod.SmallCity {
    public struct SCBuilding : ISCFeature<SCBuilding> {
        private static readonly int[] k_WealthLevelingPercent = { 0, 0, 10, 30, 100 };
        private SCCommon m_Common;
        private SCInfo<SCBuildingsInfo> m_BuildingInfo;
        private SCInfo<SCHouseholdInfo> m_HouseholdInfo;
        private bool m_WealthBuildingLeveling;


        public SCCommon Common {
            get => m_Common;
            set => m_Common = value;
        }

        public SCBuilding Create(ref SystemState state, in SCCommon common) {
            return new SCBuilding {
                m_Common = common,
                m_BuildingInfo = SCInfo<SCBuildingsInfo>.Create(ref state),
                m_HouseholdInfo = SCInfo<SCHouseholdInfo>.Create(ref state),
                m_WealthBuildingLeveling = Mod.Settings.WealthBuildingLeveling
            };
        }

        public SCBuilding Create() {
            return new SCBuilding();
        }

        public void Update(ref SystemState state) {
            m_Common.Update(ref state);
            m_BuildingInfo.Update(ref state);
            m_HouseholdInfo.Update(ref state);
        }

        public int GetConditionIncrement(int value, DynamicBuffer<Renter> renters, BuildingPropertyData buildingPropertyData) {
            if (!m_WealthBuildingLeveling || value <= 0 || 
                    buildingPropertyData.CountProperties(Game.Zones.AreaType.Residential) == 0 || renters.Length == 0)
                return value;

            int totalPercent = 0;
            int count = 0;

            for (int i = 0; i < renters.Length; i++) {
                Entity household = renters[i].m_Renter;

                if (!m_HouseholdInfo.Get().TryGetWealthLevel(household, out int wealthLevel))
                    continue;

                wealthLevel = math.clamp(wealthLevel, 0, k_WealthLevelingPercent.Length - 1);

                totalPercent += k_WealthLevelingPercent[wealthLevel];
                count++;
            }

            if (count == 0)
                return value;

            return (int)((long)value * totalPercent / (100L * count));
        }
    }
}
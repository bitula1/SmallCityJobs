using Game.Citizens;
using Game.Economy;
using Game.Prefabs;
using Game.UI.InGame;
using Unity.Collections;
using Unity.Entities;

namespace BitulaMod.SmallCity {
    public struct SCHouseholdInfo : ISCInfo<SCHouseholdInfo> {
        [ReadOnly]
        private ComponentLookup<Household> m_Households;
        [ReadOnly]
        private ComponentLookup<HouseholdMember> m_HouseholdMembers;
        [ReadOnly]
        private BufferLookup<HouseholdCitizen> m_HouseholdCitizens;
        [ReadOnly]
        private BufferLookup<Game.Economy.Resources> m_Resources;
        private CitizenHappinessParameterData m_HappinessParameters;

        public SCHouseholdInfo Create(ref SystemState state) {
            var happinessQuery = state.GetEntityQuery(ComponentType.ReadOnly<CitizenHappinessParameterData>());
            return new SCHouseholdInfo {
                m_Households = state.GetComponentLookup<Household>(true),
                m_HouseholdMembers = state.GetComponentLookup<HouseholdMember>(true),
                m_HouseholdCitizens = state.GetBufferLookup<HouseholdCitizen>(true),
                m_Resources = state.GetBufferLookup<Game.Economy.Resources>(true),
                m_HappinessParameters = happinessQuery.GetSingleton<CitizenHappinessParameterData>(),
            };
        }

        public int GetMoney(Entity citizen) {
            if (m_HouseholdMembers.TryGetComponent(citizen, out HouseholdMember member) &&
                m_Resources.HasBuffer(member.m_Household))
                return EconomyUtils.GetResources(Resource.Money, m_Resources[member.m_Household]);

            return 0;
        }
        public bool TryGetHousehold(Entity citizen, out Entity household) {
            household = Entity.Null;

            if (!m_HouseholdMembers.TryGetComponent(citizen, out HouseholdMember member))
                return false;

            household = member.m_Household;
            return household != Entity.Null;
        }
        public bool TryGetHouseholdCitizens(Entity household, out DynamicBuffer<HouseholdCitizen> citizens) {
            return m_HouseholdCitizens.TryGetBuffer(household, out citizens);
        }

        public bool TryGetWealthLevel(Entity household, out int wealthLevel) {
            wealthLevel = (int)HouseholdWealthKey.Modest;

            if (!m_Households.TryGetComponent(household, out Household data) ||
                !m_Resources.TryGetBuffer(household, out var resources))
                return false;

            int wealth = EconomyUtils.GetHouseholdTotalWealth(data, resources);

            wealthLevel = (int)CitizenUIUtils.GetHouseholdWealthKey(
                wealth, m_HappinessParameters);

            return true;
        }


        public void Update(ref SystemState state) {
            m_HouseholdMembers.Update(ref state);
            m_HouseholdCitizens.Update(ref state);
            m_Resources.Update(ref state);
            m_Households.Update(ref state);
        }
    }
}
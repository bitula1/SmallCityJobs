using Game.Buildings;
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
        [ReadOnly]
        private ComponentLookup<PropertyRenter> m_PropertyRenters;
        [ReadOnly]
        private BufferLookup<Renter> m_Renters;
        [ReadOnly]
        private ComponentLookup<ConsumptionData> m_ConsumptionDatas;
        [ReadOnly]
        private ComponentLookup<PrefabRef> m_PrefabRefs;

        public SCHouseholdInfo Create(ref SystemState state) {
            var happinessQuery = state.GetEntityQuery(ComponentType.ReadOnly<CitizenHappinessParameterData>());
            return new SCHouseholdInfo {
                m_Households = state.GetComponentLookup<Household>(true),
                m_HouseholdMembers = state.GetComponentLookup<HouseholdMember>(true),
                m_HouseholdCitizens = state.GetBufferLookup<HouseholdCitizen>(true),
                m_Resources = state.GetBufferLookup<Game.Economy.Resources>(true),
                m_HappinessParameters = happinessQuery.GetSingleton<CitizenHappinessParameterData>(),
                m_PropertyRenters = state.GetComponentLookup<PropertyRenter>(true),
                m_Renters = state.GetBufferLookup<Renter>(true),
                m_ConsumptionDatas = state.GetComponentLookup<ConsumptionData>(true),
                m_PrefabRefs = state.GetComponentLookup<PrefabRef>(true)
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
        public bool HasHouseholdResources(Entity citizen) {
            return TryGetHousehold(citizen, out Entity household) &&
                   m_Households.TryGetComponent(household, out Household data) &&
                   data.m_Resources > 0;
        }

        public bool TryGetSpendableMoney(Entity citizen, out int money) {
            money = 0;

            if (!TryGetHousehold(citizen, out Entity household) ||
                !m_Households.TryGetComponent(household, out Household data) ||
                !m_Resources.TryGetBuffer(household, out var resources) ||
                !m_PropertyRenters.TryGetComponent(household, out PropertyRenter propertyRenter))
                return false;

            money = EconomyUtils.GetHouseholdSpendableMoney(
                data, resources, ref m_Renters, ref m_ConsumptionDatas,
                ref m_PrefabRefs, propertyRenter);

            return true;
        }

        public void Update(ref SystemState state) {
            m_HouseholdMembers.Update(ref state);
            m_HouseholdCitizens.Update(ref state);
            m_Resources.Update(ref state);
            m_Households.Update(ref state);
            m_PropertyRenters.Update(ref state);
            m_Renters.Update(ref state);
            m_ConsumptionDatas.Update(ref state);
            m_PrefabRefs.Update(ref state);
        }
    }
}
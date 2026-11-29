using System;
using BitulaMod.Components;
using BitulaMod.Config;
using Game.Buildings;
using Game.Economy;
using Game.Simulation;
using HarmonyLib;
using Unity.Collections;
using Unity.Entities;

namespace BitulaMod.Patches {
    [HarmonyPatch(typeof(Game.UI.InGame.CompanySection), "QueryCompanyData")]
    public static class CompanySectionPatch {

        private static void Postfix(Game.UI.InGame.CompanySection __instance, Entity __0, NativeArray<int> ___m_Results) {
            if (!Mod.Settings.RealFinance)
                return;

            Entity company = __0;
            EntityManager em = __instance.World.EntityManager;

            if (company == Entity.Null || !em.HasComponent<CmpCompanyFinance>(company) ||
                (em.HasComponent<PropertyRenter>(company) &&
                 em.HasComponent<OfficeProperty>(em.GetComponentData<PropertyRenter>(company).m_Property)))
                return;

            CmpCompanyFinance finance = em.GetComponentData<CmpCompanyFinance>(company);

            EntityQuery timeQuery = em.CreateEntityQuery(ComponentType.ReadOnly<Game.Common.TimeData>());
            Game.Common.TimeData timeData = Game.Common.TimeData.GetSingleton(timeQuery);
            timeQuery.Dispose();

            uint frame = __instance.World.GetOrCreateSystemManaged<SimulationSystem>().frameIndex;
            uint day = (uint)TimeSystem.GetDay(frame, timeData);

            if (finance.m_Day != day)
                finance.ResetValues();

            finance[FinanceType.Income] = finance[FinanceType.ShoppingIncome] + finance[FinanceType.LeisureIncome] + finance[FinanceType.DeliveryIncome];

            finance[FinanceType.Profit] =
                finance[FinanceType.Income] - finance[FinanceType.Expenses];

            for (int i = (int)FinanceType.Income; i <= (int)FinanceType.ResourcePurchases; i++) {
                FinanceType type = (FinanceType)i;

                if (type == FinanceType.Worth)
                    continue;

                long minimum = type == FinanceType.Profit || type == FinanceType.Taxes
                    ? int.MinValue
                    : 0L;

                ___m_Results[i] = (int)Math.Min(Math.Max(finance[type], minimum), int.MaxValue);
            }
            if (em.HasBuffer<Resources>(company)) {
                ___m_Results[(int)FinanceType.Worth] = EconomyUtils.GetResources(Resource.Money, em.GetBuffer<Resources>(company, true));
            }
        }
    }
}
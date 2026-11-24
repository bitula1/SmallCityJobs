using System;
using BitulaMod.Components;
using BitulaMod.SmallCity;
using Game.Companies;
using Game.Simulation;
using HarmonyLib;
using Unity.Collections;
using Unity.Entities;

namespace BitulaMod.Patches {
    [HarmonyPatch(typeof(Game.UI.InGame.CompanySection), "QueryCompanyData")]
    public static class CompanySectionPatch {

        private static void Postfix(
            Game.UI.InGame.CompanySection __instance,
            Entity __0,
            NativeArray<int> ___m_Results) {

            Entity company = __0;
            EntityManager em = __instance.World.EntityManager;

            if (company == Entity.Null || !em.HasComponent<CmpCompanyFinance>(company))
                return;

            CmpCompanyFinance finance = em.GetComponentData<CmpCompanyFinance>(company);

            EntityQuery timeQuery = em.CreateEntityQuery(ComponentType.ReadOnly<Game.Common.TimeData>());
            Game.Common.TimeData timeData = Game.Common.TimeData.GetSingleton(timeQuery);
            timeQuery.Dispose();

            uint frame = __instance.World.GetOrCreateSystemManaged<SimulationSystem>().frameIndex;
            uint day = (uint)TimeSystem.GetDay(frame, timeData);

            long currentIncome = 0;
            long actualWages = 0;
            long actualRent = 0;
            long actualElectricity = 0;
            long actualGarbage = 0;

            if (finance.m_Day == day) {
                currentIncome = finance.m_ShoppingIncome + finance.m_LeisureIncome;
                actualWages = finance.m_Wages;
                actualRent = finance.m_Rent;
                actualElectricity = finance.m_Electricity;
            }

            int vanillaIncome = ___m_Results[0];
            int vanillaProfit = ___m_Results[2];
            int vanillaWages = ___m_Results[3];
            int vanillaRent = ___m_Results[4];
            int vanillaElectricity = ___m_Results[5];
            int vanillaGarbage = ___m_Results[8];

            long vanillaCosts = (long)vanillaIncome - vanillaProfit;
            long adjustedCosts = vanillaCosts - vanillaWages + actualWages - vanillaRent + actualRent - vanillaElectricity + actualElectricity - vanillaGarbage + actualGarbage;

            long profit = currentIncome - adjustedCosts;
            ___m_Results[0] = (int)Math.Min(Math.Max(currentIncome, 0L), int.MaxValue);
            ___m_Results[2] = (int)Math.Min(Math.Max(profit, int.MinValue), int.MaxValue);
            //Costs
            ___m_Results[3] = (int)Math.Min(Math.Max(actualWages, 0L), int.MaxValue);
            ___m_Results[4] = (int)Math.Min(Math.Max(actualRent, 0L), int.MaxValue);
            ___m_Results[5] = (int)Math.Min(Math.Max(actualElectricity, 0L), int.MaxValue);
            ___m_Results[8] = (int)Math.Min(Math.Max(actualGarbage, 0L), int.MaxValue);


        }
    }
}
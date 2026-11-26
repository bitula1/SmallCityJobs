using BitulaMod;
using HarmonyLib;
using Unity.Collections;
using Unity.Entities;

//[HarmonyPatch(typeof(Game.Simulation.ServiceCompanySystem), "OnUpdate")]
public static class ServiceCompanyTaxDebugPatch {
    private static int s_Calls;
    private static void Prefix(Game.Simulation.ServiceCompanySystem __instance) {
        EntityManager em = __instance.World.EntityManager;

        using (EntityQuery query = em.CreateEntityQuery(
            ComponentType.ReadOnly<Game.Companies.CompanyData>(),
            ComponentType.ReadOnly<Game.Companies.ServiceAvailable>(),
            ComponentType.ReadOnly<Game.Prefabs.PrefabRef>(),
            ComponentType.ReadOnly<Game.Buildings.PropertyRenter>(),
            ComponentType.ReadOnly<Game.Companies.WorkProvider>(),
            ComponentType.ReadOnly<Game.Companies.Employee>(),
            ComponentType.ReadOnly<Game.Simulation.UpdateFrame>())) {

            int taxpayers = 0;
            int withIncome = 0;
            long totalIncome = 0;

            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp)) {
                foreach (Entity company in entities) {
                    if (!em.HasComponent<Game.Agents.TaxPayer>(company))
                        continue;

                    Game.Agents.TaxPayer tax = em.GetComponentData<Game.Agents.TaxPayer>(company);

                    taxpayers++;

                    if (tax.m_UntaxedIncome != 0) {
                        withIncome++;
                        totalIncome += tax.m_UntaxedIncome;
                    }
                }
            }

            if (withIncome > 0 || ++s_Calls % 16 == 0)
                Mod.log.Info($"[SCTax] ServiceCompany taxpayers={taxpayers} withIncome={withIncome} totalIncome={totalIncome}");
        }
    }
}
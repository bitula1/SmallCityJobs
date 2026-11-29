using BitulaMod.SmallCity;
using Game.Companies;
using Game.UI.InGame;
using HarmonyLib;
using Unity.Entities;
using Unity.Mathematics;

namespace BitulaMod.Patches {
    [HarmonyPatch(typeof(StorageSection), "Visible")]
    public static class StorageSectionPatch {
        private const int kFullStorageWorkers = 15;
        private static readonly AccessTools.FieldRef<StorageSection, int> m_Capacity = AccessTools.FieldRefAccess<StorageSection, int>("<capacity>k__BackingField");        

        public static void Postfix(StorageSection __instance, Entity ___m_CompanyEntity, ref bool __result) {
            if (!Mod.Settings.RealisticStorage || !__result)
                return;

            Entity company = ___m_CompanyEntity;
            EntityManager em = __instance.World.EntityManager;

            if (company == Entity.Null ||
                !em.HasComponent<ServiceAvailable>(company) ||
                !em.HasComponent<WorkProvider>(company))
                return;

            int maxWorkers = em.GetComponentData<WorkProvider>(company).m_MaxWorkers;

            ref int capacity = ref m_Capacity(__instance);

            capacity = SCCompanyInfo.GetCommercialStorageLimit(maxWorkers, capacity);

            __result = capacity > 0;
        }
    }
}
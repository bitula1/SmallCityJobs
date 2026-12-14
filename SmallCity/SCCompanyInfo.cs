using Game.Buildings;
using Game.Companies;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BitulaMod.SmallCity {
    public struct SCCompanyInfo : ISCInfo<SCCompanyInfo> {
        private const int kCommercialStoragePerTile = 100;
        private const float kStorageScalingExponent = 1.4f;

        [ReadOnly]
        private ComponentLookup<PrefabRef> m_Prefabs;

        [ReadOnly]
        private ComponentLookup<PropertyRenter> m_PropertyRenters;

        [ReadOnly]
        private ComponentLookup<ServiceAvailable> m_ServiceAvailable;

        [ReadOnly]
        private ComponentLookup<StorageLimitData> m_StorageLimits;

        [ReadOnly]
        private ComponentLookup<SpawnableBuildingData> m_SpawnableBuildings;

        [ReadOnly]
        private ComponentLookup<BuildingData> m_Buildings;
        [ReadOnly]
        private ComponentLookup<WorkProvider> m_WorkProviders;
        [ReadOnly]
        private ComponentLookup<ServiceCompanyData> m_ServiceCompanyDatas;
        [ReadOnly]
        private ComponentLookup<Game.Companies.ProcessingCompany> m_ProcessingCompanies;
        [ReadOnly]
        private ComponentLookup<Game.Companies.ExtractorCompany> m_ExtractorCompanies;
        [ReadOnly]
        private ComponentLookup<Game.Companies.StorageCompany> m_StorageCompanies;
        [ReadOnly]
        private ComponentLookup<OfficeProperty> m_OfficeProperties;
        [ReadOnly]
        private ComponentLookup<Game.Objects.Attached> m_Attached;
        [ReadOnly]
        private BufferLookup<InstalledUpgrade> m_InstalledUpgrades;

        private bool m_RealisticStorage;
        private const int kFullStorageWorkers = 15;

        public SCCompanyInfo Create(ref SystemState state) {
            return new SCCompanyInfo {
                m_Prefabs = state.GetComponentLookup<PrefabRef>(true),
                m_PropertyRenters = state.GetComponentLookup<PropertyRenter>(true),
                m_ServiceAvailable = state.GetComponentLookup<ServiceAvailable>(true),
                m_StorageLimits = state.GetComponentLookup<StorageLimitData>(true),
                m_SpawnableBuildings = state.GetComponentLookup<SpawnableBuildingData>(true),
                m_Buildings = state.GetComponentLookup<BuildingData>(true),
                m_RealisticStorage = Mod.Settings.RealisticStorage,
                m_WorkProviders = state.GetComponentLookup<WorkProvider>(true),
                m_ServiceCompanyDatas = state.GetComponentLookup<ServiceCompanyData>(true),
                m_ProcessingCompanies = state.GetComponentLookup<Game.Companies.ProcessingCompany>(true),
                m_ExtractorCompanies = state.GetComponentLookup<Game.Companies.ExtractorCompany>(true),
                m_StorageCompanies = state.GetComponentLookup<Game.Companies.StorageCompany>(true),
                m_OfficeProperties = state.GetComponentLookup<OfficeProperty>(true),
                m_Attached = state.GetComponentLookup<Game.Objects.Attached>(true),
                m_InstalledUpgrades = state.GetBufferLookup<InstalledUpgrade>(true)
            };
        }

        public void Update(ref SystemState state) {
            m_Prefabs.Update(ref state);
            m_PropertyRenters.Update(ref state);
            m_ServiceAvailable.Update(ref state);
            m_StorageLimits.Update(ref state);
            m_SpawnableBuildings.Update(ref state);
            m_Buildings.Update(ref state);
            m_WorkProviders.Update(ref state);
            m_ServiceCompanyDatas.Update(ref state);
            m_ProcessingCompanies.Update(ref state);
            m_ExtractorCompanies.Update(ref state);
            m_StorageCompanies.Update(ref state);
            m_OfficeProperties.Update(ref state);
            m_Attached.Update(ref state);
            m_InstalledUpgrades.Update(ref state);
            m_RealisticStorage = Mod.Settings.RealisticStorage;
        }

        public bool UsesRealisticStorage(Entity company) {
            if (!m_RealisticStorage || m_StorageCompanies.HasComponent(company))
                return false;

            if (m_PropertyRenters.TryGetComponent(company, out PropertyRenter renter) &&
                m_OfficeProperties.HasComponent(renter.m_Property))
                return false;

            return IsCommercial(company) ||
                   m_ProcessingCompanies.HasComponent(company) ||
                   m_ExtractorCompanies.HasComponent(company);
        }

        public bool IsCommercial(Entity company) {
            return m_ServiceAvailable.HasComponent(company);
        }

        public bool TryGetServiceConsuming(Entity company, out int serviceConsuming) {
            serviceConsuming = 0;

            if (!m_Prefabs.TryGetComponent(company, out PrefabRef prefab) ||
                !m_ServiceCompanyDatas.TryGetComponent(prefab.m_Prefab, out ServiceCompanyData serviceCompanyData))
                return false;

            serviceConsuming = serviceCompanyData.m_ServiceConsuming;
            return true;
        }

        public int GetStorageLimit(Entity company) {
            if (!m_Prefabs.TryGetComponent(company, out PrefabRef prefab) ||
                !m_StorageLimits.TryGetComponent(prefab.m_Prefab, out StorageLimitData storageLimit))
                return int.MaxValue;

            if (m_ExtractorCompanies.HasComponent(company) &&
                m_PropertyRenters.TryGetComponent(company, out PropertyRenter renter) &&
                m_Attached.TryGetComponent(renter.m_Property, out var attached) &&
                m_InstalledUpgrades.HasBuffer(attached.m_Parent) &&
                UpgradeUtils.TryGetCombinedComponent<StorageLimitData>(
                    attached.m_Parent, out var additionalStorage,
                    ref m_Prefabs, ref m_StorageLimits, ref m_InstalledUpgrades)) {

                storageLimit.m_Limit += additionalStorage.m_Limit;
            }

            return GetAdjustedStorageLimit(company, storageLimit.m_Limit);
        }

        public int GetAdjustedStorageLimit(Entity company, int vanillaLimit) {
            if (!UsesRealisticStorage(company) ||
                vanillaLimit == int.MaxValue ||
                !m_WorkProviders.TryGetComponent(company, out WorkProvider workProvider))
                return vanillaLimit;

            return GetCommercialStorageLimit(workProvider.m_MaxWorkers, vanillaLimit);
        }

        public static int GetCommercialStorageLimit(int maxWorkers, int vanillaLimit) {
            float ratio = math.clamp(maxWorkers, 1, kFullStorageWorkers) / (float)kFullStorageWorkers;
            return (int)math.round(vanillaLimit * math.pow(ratio, kStorageScalingExponent));
        }
    }
}
using Game.Economy;
using Game.Prefabs;
using Unity.Entities;
using Unity.Mathematics;

namespace BitulaMod.SmallCity {
    public struct SCCompany : ISCFeature<SCCompany> {
        private SCCommon m_Common;
        private SCInfo<SCCompanyInfo> m_CompanyInfo;
        private bool m_RealisticStorage;
        private int m_MinimumProductionWorkers;

        public SCCommon Common {
            get => m_Common;
            set => m_Common = value;
        }

        public SCCompany Create(ref SystemState state, in SCCommon common) {
            return new SCCompany {
                m_Common = common,
                m_CompanyInfo = SCInfo<SCCompanyInfo>.Create(ref state),
                m_RealisticStorage = Mod.Settings.RealisticStorage,
                m_MinimumProductionWorkers = Mod.Settings.MinimumProductionWorkers
            };
        }

        public SCCompany Create() {
            return new SCCompany() {
                m_RealisticStorage = Mod.Settings.RealisticStorage,
                m_MinimumProductionWorkers = Mod.Settings.MinimumProductionWorkers
            };
        }

        public void Update(ref SystemState state) {
            m_Common.Update(ref state);
            m_CompanyInfo.Update(ref state);
        }
        
        public void ClampStorage(Entity company, DynamicBuffer<Resources> resources, ResourcePrefabs resourcePrefabs, ref ComponentLookup<ResourceData> resourceDatas) {
            if (!m_CompanyInfo.Get().UsesRealisticStorage(company))
                return;

            int limit = m_CompanyInfo.Get().GetStorageLimit(company);
            int remaining = math.max(0, limit);
            int refund = 0;
            for (int i = 0; i < resources.Length; i++) {
                Resources resource = resources[i];

                if (resource.m_Resource == Resource.NoResource || resource.m_Resource == Resource.Money || resource.m_Amount <= 0)
                    continue;

                if (!EconomyUtils.IsResourceHasWeight(resource.m_Resource, resourcePrefabs, ref resourceDatas))
                    continue;

                int amount = math.min(resource.m_Amount, remaining);
                if (resource.m_Amount != amount) {
                    int removed = resource.m_Amount - amount;

                    float price = EconomyUtils.GetIndustrialPrice(resource.m_Resource, resourcePrefabs, ref resourceDatas);

                    refund += (int)math.round(removed * price);

                    resource.m_Amount = amount;
                    resources[i] = resource;
                }

                remaining -= amount;
            }
            if (refund > 0) {
                EconomyUtils.AddResources(Resource.Money, refund, resources);
            }
        }

        public void AdjustStorage(Entity company, ref int storageLimit, out int lowStockAmount, out int minimumRequestAmount) {
            lowStockAmount = 4000;
            minimumRequestAmount = 2000;

            if (!m_RealisticStorage || storageLimit <= 0 || storageLimit == int.MaxValue)
                return;

            int adjustedLimit = m_CompanyInfo.Get().GetAdjustedStorageLimit(company, storageLimit);

            if (adjustedLimit >= storageLimit)
                return;

            float scale = (float)adjustedLimit / storageLimit;

            lowStockAmount = math.max(1, (int)math.round(lowStockAmount * scale));
            minimumRequestAmount = math.max(1, (int)math.round(minimumRequestAmount * scale));

            storageLimit = adjustedLimit;
        }

        public int AdjustProduction(int productionPerDay, int workerCount) {
            if (workerCount <= 0 || workerCount >= m_MinimumProductionWorkers)
                return productionPerDay;

            return (int)math.round(productionPerDay * ((float)m_MinimumProductionWorkers / workerCount));
        }

        public bool CanExport(int transportCost, int transportableAmount, int workerCount, IndustrialProcessData process, int vanillaStorageLimit, int adjustedStorageLimit) {
            if (transportableAmount <= 0)
                return false;

            const float vanillaUnitCost = 0.03f;

            if (!m_RealisticStorage || workerCount >= 20)
                return (float)transportCost / transportableAmount < vanillaUnitCost;

            float vanillaMinimum = transportCost / vanillaUnitCost;
            float ratio = math.saturate((workerCount - 5f) / 15f);
            float minimumAmount = math.lerp(math.min(500f, vanillaMinimum), vanillaMinimum, ratio);

            if (adjustedStorageLimit < vanillaStorageLimit) {
                int resourceCount = process.m_Input2.m_Resource != Resource.NoResource ? 2 : 1;

                if (process.m_Output.m_Resource != process.m_Input1.m_Resource)
                    resourceCount++;

                int outputStorageLimit = adjustedStorageLimit / resourceCount;

                minimumAmount = math.max(1f, math.min(minimumAmount, outputStorageLimit * 0.75f));
            }

            return transportableAmount >= minimumAmount;
        }
    }
}
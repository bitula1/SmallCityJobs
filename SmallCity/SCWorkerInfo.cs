using Game.Citizens;
using Game.Companies;
using Unity.Collections;
using Unity.Entities;

namespace BitulaMod.SmallCity {
    public struct SCWorkerInfo : ISCInfo<SCWorkerInfo> {
        [ReadOnly]
        private ComponentLookup<Worker> m_Workers;

        [ReadOnly]
        private ComponentLookup<WorkProvider> m_WorkProviders;

        public SCWorkerInfo Create(ref SystemState state) {
            return new SCWorkerInfo {
                m_Workers = state.GetComponentLookup<Worker>(true),
                m_WorkProviders = state.GetComponentLookup<WorkProvider>(true),
            };
        }

        public SCWorkerInfo Create() {
            return new SCWorkerInfo {
            };
        }

        public bool isEmployed(Entity citizen) {
            return m_Workers.HasComponent(citizen);
        }

        public Worker GetWorker(Entity citizenEntity) {
            return isEmployed(citizenEntity) ? m_Workers[citizenEntity] : default;
        }

        public bool TryGetWorkProvider(Entity workplace, out WorkProvider workProvider) {
            return m_WorkProviders.TryGetComponent(workplace, out workProvider);
        }

        public int GetMaxWorkers(Entity workplace) {
            return m_WorkProviders.TryGetComponent(workplace, out WorkProvider workProvider)
                ? workProvider.m_MaxWorkers
                : 0;
        }

        public void Update(ref SystemState state) {
            m_Workers.Update(ref state);
            m_WorkProviders.Update(ref state);
        }
    }
}
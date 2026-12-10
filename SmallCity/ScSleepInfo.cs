using Game.Citizens;
using Game.Prefabs;
using Game.Simulation;
using Game.Common;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BitulaMod.SmallCity {
    public struct SCSleepInfo : ISCInfo<SCSleepInfo> {
        [ReadOnly]
        private ComponentLookup<Citizen> m_Citizens;

        [ReadOnly]
        private ComponentLookup<Worker> m_Workers;

        [ReadOnly]
        private ComponentLookup<Student> m_Students;

        private EconomyParameterData m_EconomyParameters;

        public SCSleepInfo Create(ref SystemState state) {
            return new SCSleepInfo {
                m_Citizens = state.GetComponentLookup<Citizen>(true),
                m_Workers = state.GetComponentLookup<Worker>(true),
                m_Students = state.GetComponentLookup<Student>(true),
                m_EconomyParameters = state.GetEntityQuery(
                    ComponentType.ReadOnly<EconomyParameterData>()
                ).GetSingleton<EconomyParameterData>()
            };
        }

        public float2 GetSleepTime(Entity citizenEntity) {
            Citizen citizen = m_Citizens[citizenEntity];

            bool isWorker = m_Workers.TryGetComponent(citizenEntity, out Worker worker);
            bool isStudent = m_Students.TryGetComponent(citizenEntity, out Student student);

            EconomyParameterData economyParameters = m_EconomyParameters;

            return CitizenBehaviorSystem.GetSleepTime(citizenEntity, citizen, ref economyParameters, isWorker, worker, isStudent, student);
        }

        public uint GetDay(uint frame, Entity citizen, TimeData timeData) {
            float2 sleepTime = GetSleepTime(citizen);
            uint offset = (uint)(sleepTime.y * SCCommon.m_kFramesPerDay);
            uint adjustedFrame = frame >= offset ? frame - offset : 0u;

            return (uint)TimeSystem.GetDay(adjustedFrame, timeData);
        }

        public void Update(ref SystemState state) {
            m_Citizens.Update(ref state);
            m_Workers.Update(ref state);
            m_Students.Update(ref state);

            m_EconomyParameters = state.GetEntityQuery(
                ComponentType.ReadOnly<EconomyParameterData>()
            ).GetSingleton<EconomyParameterData>();
        }
    }
}
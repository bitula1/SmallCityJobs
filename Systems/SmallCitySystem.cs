using BitulaMod.Components;
using BitulaMod.SmallCity;
using Game;
using Game.Citizens;
using Game.City;
using Unity.Collections;
using Unity.Entities;

namespace BitulaMod.Systems {
    public partial class SmallCitySystem : GameSystemBase {
        private Unity.Mathematics.Random m_Random;
        private EntityQuery m_NewCompanyQuery;
        public override int GetUpdateInterval(SystemUpdatePhase phase) {
            return 16;
        }
        private EntityQuery m_NewCitizenQuery;
        private EntityQuery m_AllCitizenQuery;
        private int m_LastProgression = -1;

        protected override void OnCreate() {
            base.OnCreate();

            m_NewCitizenQuery = GetEntityQuery(
                ComponentType.ReadOnly<Citizen>(),
                ComponentType.Exclude<CmpSmallCityJobs>()
            );

            m_AllCitizenQuery = GetEntityQuery(
                ComponentType.ReadOnly<Citizen>(),
                ComponentType.ReadWrite<CmpSmallCityJobs>()
            );

            m_NewCompanyQuery = GetEntityQuery(
                ComponentType.ReadOnly<Game.Companies.CompanyData>(),
                ComponentType.ReadOnly<Game.Economy.Resources>(),
                ComponentType.Exclude<CmpCompanyFinance>(),
                ComponentType.Exclude<Game.Common.Created>(),
                ComponentType.Exclude<Game.Common.Deleted>(),
                ComponentType.Exclude<Game.Tools.Temp>()
            );

            uint seed = (uint)System.Environment.TickCount;
            if (seed == 0)
                seed = 1;

            m_Random = new Unity.Mathematics.Random(seed);

            RequireForUpdate<Population>();
        }

        protected override void OnDestroy() {
            base.OnDestroy();
        }

        protected override void OnUpdate() {
            int population = SystemAPI.GetSingleton<Population>().m_Population;
            int progression = SmallCity<SCJob>.GetProgression(population);
            if (Mod.Settings.RealFinance && !m_NewCompanyQuery.IsEmptyIgnoreFilter) {
                NativeArray<Entity> companies = m_NewCompanyQuery.ToEntityArray(Allocator.Temp);

                EntityManager.AddComponent<CmpCompanyFinance>(m_NewCompanyQuery);

                uint day = (uint)Game.Simulation.TimeSystem.GetDay( World.GetOrCreateSystemManaged<Game.Simulation.SimulationSystem>().frameIndex,
                    SystemAPI.GetSingleton<Game.Common.TimeData>());

                foreach (Entity company in companies) {
                    EntityManager.SetComponentData(company, new CmpCompanyFinance {
                        m_Day = day
                    });
                }

                companies.Dispose();
            }

            NativeArray<Entity> newCitizens = default;

            if (!m_NewCitizenQuery.IsEmptyIgnoreFilter) {
                newCitizens = m_NewCitizenQuery.ToEntityArray(Allocator.Temp);
                EntityManager.AddComponent<CmpSmallCityJobs>(m_NewCitizenQuery);
            }

            if (progression != m_LastProgression) {
                NativeArray<Entity> allCitizens =
                    m_AllCitizenQuery.ToEntityArray(Allocator.Temp);

                foreach (Entity citizen in allCitizens) {
                    CmpSmallCityJobs cmp =
                        EntityManager.GetComponentData<CmpSmallCityJobs>(citizen);

                    cmp.m_UseSmallCityBehaviour =
                        m_Random.NextInt(100) >= progression;

                    EntityManager.SetComponentData(citizen, cmp);
                }

                allCitizens.Dispose();
                m_LastProgression = progression;
            } else if (newCitizens.IsCreated) {
                foreach (Entity citizen in newCitizens) {
                    CmpSmallCityJobs cmp =
                        EntityManager.GetComponentData<CmpSmallCityJobs>(citizen);

                    cmp.m_UseSmallCityBehaviour =
                        m_Random.NextInt(100) >= progression;

                    EntityManager.SetComponentData(citizen, cmp);
                }
            }

            if (newCitizens.IsCreated)
                newCitizens.Dispose();
        }
    }
}

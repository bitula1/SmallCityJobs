using BitulaMod.Components;
using BitulaMod.Override;
using Game.Agents;
using Game.Citizens;
using Game.Companies;
using Game.Economy;
using Unity.Entities;
using Unity.Mathematics;
using static Unity.Burst.Intrinsics.X86.Avx;

namespace BitulaMod.SmallCity {
    public struct SCLeisure : ISCFeature<SCLeisure> {
        private bool m_NormalLeisure;
        private int m_NormalLeisureMin;
        private int m_NormalLeisureMax;
        private int m_LeisureIntervalMin;
        private int m_LeisureIntervalMax;
        private int m_SpendingLeisureMin;
        private int m_SpendingLeisureMax;
        private int m_LeisureMaxFailedAttempts;
        private SCInfo<SCHouseholdInfo> m_Household;
        private SCInfo<SCLeisureInfo> m_LeisureInfo;
        private SCInfo<SCCompanyInfo> m_Company;
        private SCCommon m_Common;
        private ComponentLookup<CmpDesiredLeisureType> m_DesiredLeisureTypes;
        private ComponentLookup<CmpDesiredProviderFound> m_DesiredProviderFound;
        private ComponentLookup<CmpAvailableProviderFound> m_AvailableProviderFound;
        private ComponentLookup<CmpLeisureAttempts> m_LeisureAttempts;
        private ComponentLookup<CmpLeisureStart> m_LeisureStarts;
        private ComponentLookup<CmpLeisureProviderFull> m_LeisureProviderFull;
        private ComponentLookup<CmpLeisureProviderNoResource> m_LeisureProviderNoResource;

        public SCCommon Common {
            get => m_Common;
            set => m_Common = value;
        }

        public SCLeisure Create(ref SystemState state, in SCCommon common) {
           
            return new SCLeisure {
                m_Common = common,

                m_NormalLeisure = Mod.Settings.NormalLeisure,
                m_NormalLeisureMin = Mod.Settings.NormalLeisureMin,
                m_NormalLeisureMax = Mod.Settings.NormalLeisureMax,
                m_LeisureIntervalMin = Mod.Settings.LeisureIntervalMin,
                m_LeisureIntervalMax = Mod.Settings.LeisureIntervalMax,
                m_SpendingLeisureMin = Mod.Settings.SpendingLeisureMin,
                m_SpendingLeisureMax = Mod.Settings.SpendingLeisureMax,
                m_LeisureMaxFailedAttempts = Mod.Settings.LeisureMaxFailedAttempts,

                m_DesiredLeisureTypes = state.GetComponentLookup<CmpDesiredLeisureType>(true),
                m_DesiredProviderFound = state.GetComponentLookup<CmpDesiredProviderFound>(true),
                m_AvailableProviderFound = state.GetComponentLookup<CmpAvailableProviderFound>(true),
                m_LeisureStarts = state.GetComponentLookup<CmpLeisureStart>(true),
                m_LeisureAttempts = state.GetComponentLookup<CmpLeisureAttempts>(true),
                m_LeisureProviderFull = state.GetComponentLookup<CmpLeisureProviderFull>(true),
                m_LeisureProviderNoResource = state.GetComponentLookup<CmpLeisureProviderNoResource>(true),
                m_Household = SCInfo<SCHouseholdInfo>.Create(ref state),
                m_LeisureInfo = SCInfo<SCLeisureInfo>.Create(ref state),
                m_Company = SCInfo<SCCompanyInfo>.Create(ref state)
            };
        }



        public SCLeisure Create() {
            return new SCLeisure {
                m_NormalLeisure = Mod.Settings.NormalLeisure,
                m_NormalLeisureMin = Mod.Settings.NormalLeisureMin,
                m_NormalLeisureMax = Mod.Settings.NormalLeisureMax,
                m_LeisureIntervalMin = Mod.Settings.LeisureIntervalMin,
                m_LeisureIntervalMax = Mod.Settings.LeisureIntervalMax,
                m_SpendingLeisureMin = Mod.Settings.SpendingLeisureMin,
                m_SpendingLeisureMax = Mod.Settings.SpendingLeisureMax,
            };
        }

        public bool IsSmallCityBehaviour(Entity citizen) {
            return m_Common.IsSmallCityBehaviour(citizen);
        }

        public bool HasLeisureSchedule(Entity citizenEntity) {
            if (citizenEntity == Entity.Null || !m_LeisureStarts.HasComponent(citizenEntity)
                || !m_Common.IsSmallCityBehaviour(citizenEntity) || !m_NormalLeisure)
                return false;

            CmpLeisureStart leisure = m_LeisureStarts[citizenEntity];
            uint currentFrame = m_Common.GetSimulationFrame();
            return leisure.m_EndFrame != 0 && leisure.m_StartFrame <= currentFrame && leisure.m_EndFrame > currentFrame;
        }

        public int GetLeisureChance(Entity citizen) {
            Citizen citizenData = m_Common.GetCitizenData(citizen);
            return Unity.Mathematics.Random.CreateFromIndex(
                (uint)((int)citizenData.m_PseudoRandom + 10000)
            ).NextInt(m_NormalLeisureMin, m_NormalLeisureMax + 1);
        }

        public int GetLeisureChance(Citizen citizen) {
            return Unity.Mathematics.Random.CreateFromIndex(
                (uint)((int)citizen.m_PseudoRandom + 10000)
            ).NextInt(m_NormalLeisureMin, m_NormalLeisureMax + 1);
        }

        public byte GetLeisureDesireLevel(Citizen citizen) {
            int chance = GetLeisureChance(citizen);
            return (byte)(1 + math.clamp((chance - m_NormalLeisureMin) * 5 / (m_NormalLeisureMax - m_NormalLeisureMin + 1), 0, 4));
        }

        public bool UsesNormalLeisure(Entity citizen) {
            return m_NormalLeisure && IsSmallCityBehaviour(citizen);
        }

        public bool DoLeisure(Entity citizen, uint simulationFrame) {
            if (!UsesNormalLeisure(citizen))
                return true;

            bool attemptActive = m_LeisureInfo.Get().IsAttemptActive(citizen);

            if ((!attemptActive && !m_Common.IsIdle(citizen)) || EndOfAttempts(citizen))
                return false;

            Citizen citizenData = m_Common.GetCitizenData(citizen);
            int chance = GetLeisureChance(citizen);
            uint period = simulationFrame / CitizenBehaviorSystem.kLeisureSeekerCooldownFrames;
            int roll = Unity.Mathematics.Random.CreateFromIndex(
                (uint)citizenData.m_PseudoRandom + 20000u + period
            ).NextInt(100);
            bool result = attemptActive || roll < chance;
            if (result) {
                if (result) {
                    SetAttemptActive(citizen, true);
                    m_Common.SetEventToWatch(CustomEventType.NoCityIndoors);
                    m_Common.SetEventToWatch(CustomEventType.NoEntertainment);
                    m_Common.SetEventToWatch(CustomEventType.NoCityPark);
                    m_Common.SetEventToWatch(CustomEventType.NoMeals);
                    m_Common.SetEventToWatch(CustomEventType.NoCommercial);
                    m_Common.SetEventToWatch(CustomEventType.NoCityBeach);
                    m_Common.SetEventToWatch(CustomEventType.NoLeisureProvider);
                    m_Common.SetEventToWatch(CustomEventType.ServiceFull);
                    m_Common.SetEventToWatch(CustomEventType.LeisureNoResource);
                    m_Common.SetEventToWatch(CustomEventType.LeisureNoPath);
                    m_Common.SetEventToWatch(CustomEventType.NoZoo);
                    m_Common.SetEventToWatch(CustomEventType.NoAmusementPark);
                    m_Common.SetEventToWatch(CustomEventType.NoNatureReserve);
                    m_Common.SetHint(EventHint.CounterWatchEvent);
                    m_Common.SetHint(EventHint.DirectPreviousMessage);
                    m_Common.SetWatchHint(EventHint.WatchEvent);
                    m_Common.Send(citizen, CustomEventType.DoLeisure);
                }
            } else {
                m_Common.SetHint(EventHint.SendThenWatchEvent);
                m_Common.SetEventToWatch(CustomEventType.DoLeisure);
                m_Common.Send(citizen, CustomEventType.WantNoLeisure);
            }
            return result;
        }

        public bool TryGetNormalServiceUse(Entity citizen, Entity company, out int serviceUse) {
            serviceUse = 0;

            if (!UsesNormalLeisure(citizen) ||
                !m_Company.Get().TryGetServiceConsuming(company, out int serviceConsuming))
                return false;

            serviceUse = math.max((int)(serviceConsuming / 5f), 1);
            return true;
        }

        public float GetLeisureIncomeWeight(Entity citizen, int disposableIncome, int affluenceIncome, float threshold) {
            if (UsesNormalLeisure(citizen))
                return 1f;

            return math.smoothstep(threshold, 1f,
                math.max(0.01f, (float)disposableIncome / affluenceIncome));
        }

        public bool PrintLeisureIssue(Entity citizen, LeisureType desired) {
            if (desired == LeisureType.Count)
                return false;
            m_Common.SetWatchHint(EventHint.CounterWatchEvent);
            m_Common.SetHint(EventHint.CanRepeat);            

            if (GetDesiredProviderFound(citizen)) {
                if (GetAvailableProviderFound(citizen))
                    m_Common.Send(citizen, CustomEventType.LeisureNoPath);
                else if (GetProviderFull(citizen))
                    m_Common.Send(citizen, CustomEventType.ServiceFull);
                else if (GetProviderNoResource(citizen))
                    m_Common.Send(citizen, CustomEventType.LeisureNoResource);
                else
                    m_Common.Send(citizen, CustomEventType.NoLeisureProvider);

                return true;
            }

            switch (desired) {
                case LeisureType.Meals:
                    m_Common.Send(citizen, CustomEventType.NoMeals);
                    break;
                case LeisureType.CityPark:
                case LeisureType.CityPark2:
                    m_Common.Send(citizen, CustomEventType.NoCityPark);
                    break;
                case LeisureType.CityIndoors:
                    m_Common.Send(citizen, CustomEventType.NoCityIndoors);
                    break;
                case LeisureType.Entertainment:
                    m_Common.Send(citizen, CustomEventType.NoEntertainment);
                    break;
                case LeisureType.Commercial:
                    m_Common.Send(citizen, CustomEventType.NoCommercial);
                    break;
                case LeisureType.CityBeach:
                    m_Common.Send(citizen, CustomEventType.NoCityBeach);
                    break;
                case LeisureType.Zoo:
                    m_Common.Send(citizen, CustomEventType.NoZoo);
                    break;
                case LeisureType.AmusementPark:
                    m_Common.Send(citizen, CustomEventType.NoAmusementPark);
                    break;
                case LeisureType.NatureReserve:
                    m_Common.Send(citizen, CustomEventType.NoNatureReserve);
                    break;

                default:
                    m_Common.Send(citizen, CustomEventType.NoLeisureProvider);
                    //m_Common.AddParameter($"LeisureType: {(int)desired}");
                    //m_Common.Send(citizen, CustomEventType.DebugMessage);
                    break;
            }
            return true;
        }

        public void SetDesiredLeisureType(Entity citizen, LeisureType type, byte desire) {
            CmpDesiredLeisureType component = new CmpDesiredLeisureType {
                m_Type = type,
                m_Desire = desire
            };

            if (m_DesiredLeisureTypes.HasComponent(citizen))
                m_Common.SetCmp(citizen, component);
            else
                m_Common.AddCmp(citizen, component);
        }

        public LeisureType GetDesiredLeisureType(Entity citizen) {
            if (!m_DesiredLeisureTypes.HasComponent(citizen))
                return LeisureType.Count;

            return m_DesiredLeisureTypes[citizen].m_Type;
        }

        public void SetLeisureStart(Entity citizen, Entity destination) {
            if (m_Common.IsSmallCityBehaviour(citizen) && m_NormalLeisure) {
                uint startFrame = m_Common.GetSimulationFrame();
                CmpLeisureStart component = new CmpLeisureStart {
                    m_StartFrame = startFrame,
                    m_EndFrame = LeisureEndFrame(citizen, m_Common.GetLastPossibleFrame(citizen), startFrame),
                    m_StartMoney = m_Household.Get().GetMoney(citizen)
                };

                if (m_LeisureStarts.HasComponent(citizen))
                    m_Common.SetCmp(citizen, component);
                else
                    m_Common.AddCmp(citizen, component);
                SetAttemptActive(citizen, false);
            }
            m_Common.Send(citizen, CustomEventType.FoundLeisureAt, destination);
        }

        public void SetAttemptActive(Entity citizen, bool active) {
            if (m_LeisureAttempts.TryGetComponent(citizen, out var attempts)) {
                attempts.m_Active = active;
                m_Common.AddCmp(citizen, attempts);
                return;
            }

            if (!active)
                return;

            m_Common.AddCmp(citizen, new CmpLeisureAttempts {
                m_Day = m_Common.GetDay(citizen),
                m_TryCount = 0,
                m_Active = true
            });
        }

        public uint GetLeisureStartFrame(Entity citizen) {
            if (!m_LeisureStarts.HasComponent(citizen))
                return 0;

            return m_LeisureStarts[citizen].m_StartFrame;
        }

        public uint GetLeisureEndFrame(Entity citizen) {
            if (!m_LeisureStarts.HasComponent(citizen))
                return 0;

            return m_LeisureStarts[citizen].m_EndFrame;
        }

        public void ResetProviderRejections(Entity citizen) {
            m_Common.AddCmp(citizen, new CmpLeisureProviderFull { m_Value = false });
            m_Common.AddCmp(citizen, new CmpLeisureProviderNoResource { m_Value = false });
        }

        public void SetProviderFull(Entity citizen) {
            m_Common.AddCmp(citizen, new CmpLeisureProviderFull { m_Value = true });
        }

        public void SetProviderNoResource(Entity citizen) {
            m_Common.AddCmp(citizen, new CmpLeisureProviderNoResource { m_Value = true });
        }

        public bool GetProviderFull(Entity citizen) {
            return m_LeisureProviderFull.TryGetComponent(citizen, out var component) && component.m_Value;
        }

        public bool GetProviderNoResource(Entity citizen) {
            return m_LeisureProviderNoResource.TryGetComponent(citizen, out var component) && component.m_Value;
        }

        public void SetDesiredProviderFound(Entity citizen) {
            m_Common.SetCmp(citizen, new CmpDesiredProviderFound { m_Value = true });
        }

        public void SetAvailableProviderFound(Entity citizen) {
            m_Common.SetCmp(citizen, new CmpAvailableProviderFound { m_Value = true });
        }

        public void CreateDesiredProviderFound(Entity citizen) {
            CmpDesiredProviderFound component = new CmpDesiredProviderFound {
                m_Value = false
            };

            if (m_DesiredProviderFound.HasComponent(citizen))
                m_Common.SetCmp(citizen, component);
            else
                m_Common.AddCmp(citizen, component);
        }

        public void CreateAvailableProviderFound(Entity citizen) {
            CmpAvailableProviderFound component = new CmpAvailableProviderFound {
                m_Value = false
            };

            if (m_AvailableProviderFound.HasComponent(citizen))
                m_Common.SetCmp(citizen, component);
            else
                m_Common.AddCmp(citizen, component);
        }

        public bool GetDesiredProviderFound(Entity citizen) {
            return m_DesiredProviderFound.HasComponent(citizen) &&
                   m_DesiredProviderFound[citizen].m_Value;
        }

        public bool GetAvailableProviderFound(Entity citizen) {
            return m_AvailableProviderFound.HasComponent(citizen) &&
                   m_AvailableProviderFound[citizen].m_Value;
        }

        public uint LeisureEndFrame(Entity citizen, uint lastPossibleFrame) {
            
            uint startFrame = GetLeisureStartFrame(citizen);
            return LeisureEndFrame(citizen, lastPossibleFrame, startFrame);
        }
        public uint LeisureEndFrame(Entity citizen, uint lastPossibleFrame, uint startFrame) {
            if (startFrame == 0 || lastPossibleFrame <= startFrame)
                return 0;

            uint day = m_Common.GetDay(startFrame, citizen);
            Citizen citizenData = m_Common.GetCitizenData(citizen);
            float percent = Unity.Mathematics.Random.CreateFromIndex(
                (uint)citizenData.m_PseudoRandom + 30000u + day
            ).NextFloat(m_LeisureIntervalMin / 100f, (m_LeisureIntervalMax - DesireLengthPercentReduction(citizenData)) / 100f);

            uint duration = lastPossibleFrame - startFrame;
            uint endFrame = startFrame + (uint)(duration * percent);

            return endFrame;
        }

        public bool IsEndOfLeisure(Entity citizen) {
            uint simulationFrame = m_Common.GetSimulationFrame();
            if (!m_Common.IsSmallCityBehaviour(citizen) || !m_NormalLeisure)
                return true;

            uint endFrame = GetLeisureEndFrame(citizen);

            if (endFrame == 0)
                return true;
            return simulationFrame >= endFrame;
        }

        private float DesireLengthPercentReduction(Citizen citizen) {
            if (m_NormalLeisureMax <= m_NormalLeisureMin)
                return 0f;

            int desire = GetLeisureChance(citizen);

            float desireFactor =
                (desire - m_NormalLeisureMin) /
                (float)(m_NormalLeisureMax - m_NormalLeisureMin);

            return (m_LeisureIntervalMax - m_LeisureIntervalMin) * (1f - desireFactor);
        }
        public bool IsEndOfSpending(Entity citizen) {
            if (!m_Common.IsSmallCityBehaviour(citizen) || !m_NormalLeisure)
                return false;

            if (!m_LeisureStarts.TryGetComponent(citizen, out CmpLeisureStart leisureStart))
                return false;

            if (leisureStart.m_StartMoney <= 0)
                return true;

            if (!m_Common.GetHouseholdMembers().TryGetComponent(citizen, out HouseholdMember householdMember))
                return false;

            if (!m_Common.GetResources().TryGetBuffer(householdMember.m_Household, out DynamicBuffer<Game.Economy.Resources> resources))
                return false;

            int currentMoney = EconomyUtils.GetResources(Resource.Money, resources);

            Citizen citizenData = m_Common.GetCitizenData(citizen);

            uint day = m_Common.GetDay(leisureStart.m_StartFrame, citizen);

            float percent = Unity.Mathematics.Random.CreateFromIndex(
                (uint)citizenData.m_PseudoRandom + 40000u + day
            ).NextFloat(
                m_SpendingLeisureMin / 100f,
                m_SpendingLeisureMax / 100f
            );

            int maxSpend = (int)(leisureStart.m_StartMoney * percent);
            int spent = leisureStart.m_StartMoney - currentMoney;
            return spent >= maxSpend;
        }

        public void SetLeisureAttempts(Entity citizen) {
            if (!m_Common.IsSmallCityBehaviour(citizen) || !m_NormalLeisure)
                return;

            uint day = m_Common.GetDay(citizen);

            CmpLeisureAttempts attempts = m_LeisureAttempts.HasComponent(citizen)
                ? m_LeisureAttempts[citizen]
                : default;

            if (attempts.m_Day != day) {
                attempts.m_Day = day;
                attempts.m_TryCount = 0;
            }

            if (attempts.m_TryCount < m_LeisureMaxFailedAttempts) {
                attempts.m_TryCount++;

                if (attempts.m_TryCount == m_LeisureMaxFailedAttempts) {
                    attempts.m_Active = false;
                    PrintOutOfAttempts(citizen);
                }
            }

            m_Common.AddCmp(citizen, attempts);
        }

        public void ResetAttempts(Entity citizen) {
            if (!m_Common.IsSmallCityBehaviour(citizen) || !m_NormalLeisure)
                return;

            m_Common.AddCmp(citizen, new CmpLeisureAttempts {
                m_Day = m_Common.GetDay(citizen),
                m_TryCount = 0
            });
        }

        public bool EndOfAttempts(Entity citizen) {
            if (!m_NormalLeisure || !m_Common.IsSmallCityBehaviour(citizen))
                return false;

            uint day = m_Common.GetDay(citizen);

            return m_LeisureAttempts.TryGetComponent(citizen, out CmpLeisureAttempts attempts)
                && attempts.m_Day == day
                && attempts.m_TryCount >= m_LeisureMaxFailedAttempts;
        }

        public void PrintOutOfAttempts(Entity citizen) {
            m_Common.SetHint(EventHint.SendThenWatchEvent);
            m_Common.SetEventToWatch(CustomEventType.DoLeisure);
            m_Common.Send(citizen, CustomEventType.LeisureTryEnd);
        }

        public void Update(ref SystemState state) {
            throw new System.NotImplementedException();
        }
    }
}

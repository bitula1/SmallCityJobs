using System;
using Colossal.Entities;
using Game.Agents;
using Game.Areas;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Debug;
using Game.Economy;
using Game.Net;
using Game.Objects;
using Game.Pathfind;
using Game.Policies;
using Game.Prefabs;
using Game.Tools;
using Game.Vehicles;
using Game.Zones;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using BitulaMod.SmallCity;
using Game.Simulation;

namespace BitulaMod {
    [BurstCompile]
    public struct SetupLeisureTargetJob : IJobChunk {
        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
            // Village Life: use the chunk index for deferred provider tracking writes.
            m_SmallCityLeisure.SetCommandBuffer(m_CommandBuffer, unfilteredChunkIndex);

            float wrongLeisureTypePenalty = this.m_LeisurePathfindParameters.m_WrongLeisureTypePenalty;
            float baseRandomMaxPenalty = this.m_LeisurePathfindParameters.m_BaseRandomMaxPenalty;
            NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
            NativeArray<ServiceAvailable> nativeArray2 = chunk.GetNativeArray<ServiceAvailable>(ref this.m_ServiceAvailableType);
            NativeArray<PrefabRef> nativeArray3 = chunk.GetNativeArray<PrefabRef>(ref this.m_PrefabType);
            NativeArray<float> nativeArray4 = new NativeArray<float>(nativeArray.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            NativeArray<float> nativeArray5 = new NativeArray<float>(nativeArray.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            NativeArray<float> nativeArray6 = new NativeArray<float>(nativeArray.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            VisitLocationContext visitLocationContext = this.BuildVisitLocationContext();
            for (int i = 0; i < nativeArray.Length; i++) {
                // Village Life: do not evaluate companies without rented premises.
                if (m_CompanyDatas.HasComponent(nativeArray[i]) && !m_PropertyRenters.HasComponent(nativeArray[i]))
                    continue;
                float num;
                nativeArray6[i] = (LeisureUtils.TryGetServiceUsePerDay(nativeArray[i], nativeArray3[i].m_Prefab, in this.m_LeisureConfig, ref visitLocationContext, ref this.m_ServiceUseContext, out num) ? (num / LeisureSystem.GetCitizenUpdatesPerDay()) : 0f);
                int num2;
                int num3;
                if (!LeisureUtils.TryGetProviderVisitors(nativeArray[i], nativeArray3[i].m_Prefab, ref visitLocationContext, out num2, out num3)) {
                    nativeArray4[i] = -1f;
                    nativeArray5[i] = -1f;
                } else {
                    Entity visitLocation = LeisureUtils.GetVisitLocation(nativeArray[i], ref visitLocationContext.m_PropertyRenters);
                    int num4;
                    this.m_InboundVisitors.TryGetValue(visitLocation, out num4);
                    nativeArray4[i] = (float)num2 / (float)num3;
                    nativeArray5[i] = (float)(visitLocationContext.m_LocationVisitors[visitLocation].Length + num4) / (float)num3;
                }
            }
            FixedList64Bytes<int> fixedList64Bytes = default(FixedList64Bytes<int>);
            fixedList64Bytes.Length = 13;
            for (int j = 0; j < this.m_SetupData.Length; j++) {
                Entity entity;
                PathfindTargetSeeker<PathfindSetupBuffer> pathfindTargetSeeker;
                this.m_SetupData.GetItem(j, out entity, out pathfindTargetSeeker);
                LeisureType value = (LeisureType)pathfindTargetSeeker.m_SetupQueueTarget.m_Value;
                Entity entity2 = pathfindTargetSeeker.m_SetupQueueTarget.m_Entity;
                CurrentBuilding currentBuilding;
                Entity entity3 = (this.m_CurrentBuildings.TryGetComponent(entity2, out currentBuilding) ? currentBuilding.m_CurrentBuilding : Entity.Null);
                float num5;
                float num6;
                this.GetPlannableVisits(entity2, out num5, out num6);
                float districtLeisureBonus = this.m_LeisurePathfindParameters.GetDistrictLeisureBonus(num5);
                float penaltyUrgencyFactor = this.m_LeisurePathfindParameters.GetPenaltyUrgencyFactor(num5);
                float penaltyUrgencyFactor2 = this.m_LeisurePathfindParameters.GetPenaltyUrgencyFactor(num6);
                bool flag = this.m_TraceCandidates && this.m_LeisureCandidates.HasBuffer(entity2);
                for (int k = 0; k < nativeArray.Length; k++) {
                    Entity entity4 = nativeArray[k];
                    // Village Life: preserve the old company filter.
                    if (m_CompanyDatas.HasComponent(entity4) && !m_PropertyRenters.HasComponent(entity4))
                        continue;
                    LeisureCandidate leisureCandidate = new LeisureCandidate {
                        m_Provider = entity4
                    };
                    Game.Buildings.AmusementRideBuilding amusementRideBuilding;
                    if (this.m_BuildingDatas.HasComponent(entity4) && BuildingUtils.CheckOption(this.m_BuildingDatas[entity4], BuildingOption.Inactive)) {
                        this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.Inactive, flag, entity2, ref leisureCandidate);
                    } else if (LeisureUtils.TryGetRide(entity4, ref this.m_PropertyRenters, ref this.m_RideBuildings, out amusementRideBuilding) && (amusementRideBuilding.m_Flags & AmusementRideFlags.OutOfOrder) != AmusementRideFlags.None) {
                        this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.RideOutOfOrder, flag, entity2, ref leisureCandidate);
                    } else if (OverlayDistrictUtils.IsOutsideRequiredDistrict(entity4, ref this.m_Efficiencies, ref this.m_Owners, ref this.m_PropertyRenters)) {
                        this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.OutsideRequiredDistrict, flag, entity2, ref leisureCandidate);
                    } else {
                        Entity prefab = nativeArray3[k].m_Prefab;
                        if (!this.m_LeisureProviderDatas.HasComponent(prefab)) {
                            this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.NotLeisureProvider, flag, entity2, ref leisureCandidate);
                        } else {
                            LeisureProviderData leisureProviderData = this.m_LeisureProviderDatas[prefab];
                            // Village Life: record exact-type providers before availability checks.
                            if (value == leisureProviderData.m_LeisureType)
                                m_SmallCityLeisure.Get().SetDesiredProviderFound(entity2);
                            leisureCandidate.m_LeisureType = leisureProviderData.m_LeisureType;
                            if (LeisureUtils.IsMeetingLeisureType(leisureProviderData.m_LeisureType)) {
                                this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.MeetingLeisureType, flag, entity2, ref leisureCandidate);
                            } else {
                                float num7 = 0f;
                                float num8 = 0f;
                                Entity entity5 = Entity.Null;
                                if (this.m_AreaVisitors.HasComponent(entity2) && this.m_AreaVisitors.IsComponentEnabled(entity2)) {
                                    entity5 = this.m_AreaVisitors[entity2].m_VisitorEntity;
                                }
                                if (entity5 == Entity.Null && entity3 != Entity.Null && LeisureUtils.GetVisitLocation(entity4, ref this.m_PropertyRenters) == entity3) {
                                    int num9 = fixedList64Bytes[5] + 1;
                                    fixedList64Bytes[5] = num9;
                                } else {
                                    DynamicBuffer<VisitedLeisures> dynamicBuffer;
                                    if (entity5 != Entity.Null && this.m_VisitedLeisures.TryGetBuffer(entity5, out dynamicBuffer)) {
                                        bool flag2 = false;
                                        for (int l = 0; l < dynamicBuffer.Length; l++) {
                                            if (dynamicBuffer[l].m_Entity == entity4) {
                                                flag2 = true;
                                                break;
                                            }
                                        }
                                        if (flag2) {
                                            this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.AlreadyVisited, flag, entity2, ref leisureCandidate);
                                            goto IL_0838;
                                        }
                                    }
                                    CurrentOverlayDistrict overlayDistrict = AreaUtils.GetOverlayDistrict(entity4, ref this.m_CurrentOverlayDistricts, ref this.m_PropertyRenters);
                                    bool flag3 = overlayDistrict.m_District != Entity.Null && this.m_LeisureDistricts.HasComponent(overlayDistrict.m_District);
                                    leisureCandidate.m_PartOfLeisureDistrict = flag3;
                                    bool flag4 = false;
                                    bool flag5 = false;
                                    bool flag6 = false;
                                    LeisureState leisureState;
                                    if (entity5 != Entity.Null && this.m_LeisureStates.TryGetComponent(entity5, out leisureState) && leisureState.m_LeisureDistrict != Entity.Null) {
                                        if (overlayDistrict.m_District != leisureState.m_LeisureDistrict) {
                                            this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.OtherDistrict, flag, entity2, ref leisureCandidate);
                                            goto IL_0838;
                                        }
                                        DynamicBuffer<VisitedLeisures> dynamicBuffer2;
                                        flag4 = this.m_VisitedLeisures.TryGetBuffer(entity5, out dynamicBuffer2) && dynamicBuffer2.Length > 0;
                                        flag5 = leisureState.m_VisitAmenities;
                                        flag6 = true;
                                    }
                                    if (IsBlockedByAmenityRules(flag4, flag5, value, flag3, leisureProviderData)) {
                                        this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.AmenityRules, flag, entity2, ref leisureCandidate);
                                    } else {
                                        if (value != leisureProviderData.m_LeisureType) {
                                            if (m_SmallCityLeisure.Get().UsesNormalLeisure(entity2))
                                                goto IL_0838;

                                            num7 += wrongLeisureTypePenalty;
                                            leisureCandidate.m_WrongTypePenalty = wrongLeisureTypePenalty;
                                        }
                                        if (flag3) {
                                            if (!flag6) {
                                                num7 += districtLeisureBonus;
                                                leisureCandidate.m_DistrictBonus = districtLeisureBonus;
                                                CitizenPathfindSetup.LeisureDistrictScore leisureDistrictScore;
                                                if (this.m_LeisureDistrictScores.TryGetValue(overlayDistrict.m_District, out leisureDistrictScore)) {
                                                    float expectedFairPrice = LeisureReviewUtils.GetExpectedFairPrice(in this.m_LeisureConfig, in this.m_LeisurePathfindParameters, leisureDistrictScore.m_PointsPerVisit, leisureDistrictScore.m_ProviderCount, num5);
                                                    leisureCandidate.m_DistrictScorePenalty = leisureDistrictScore.m_ReviewPenalty + this.m_LeisurePathfindParameters.GetFeePenalty((float)leisureDistrictScore.m_EntryFee, expectedFairPrice);
                                                    num7 += leisureCandidate.m_DistrictScorePenalty;
                                                }
                                            }
                                            int leisurePoints = LeisureUtils.GetLeisurePoints(entity4, ref this.m_LeisurePoints);
                                            leisureCandidate.m_LeisurePointsBonus = (float)(leisurePoints - this.m_LeisureConfig.m_DefaultLeisurePoints) * this.m_LeisurePathfindParameters.m_LeisurePointsBonusPerPoint;
                                            num7 += leisureCandidate.m_LeisurePointsBonus;
                                        }
                                        if (!flag4 || !flag5) {
                                            leisureCandidate.m_RandomPenalty = pathfindTargetSeeker.m_RandomSeed.GetRandom(entity4.Index).NextFloat(baseRandomMaxPenalty) - baseRandomMaxPenalty / 2f;
                                            num7 += leisureCandidate.m_RandomPenalty;
                                        }
                                        if (nativeArray2.Length > 0 && this.m_ServiceDatas.HasComponent(prefab)) {
                                            float serviceAvailability = LeisureUtils.GetServiceAvailability(entity4, prefab, nativeArray2[k].m_ServiceAvailable, ref this.m_IndustrialProcessDatas, ref this.m_Resources);
                                            leisureCandidate.m_Stored = (int)serviceAvailability;
                                            if (serviceAvailability <= 0f || serviceAvailability < nativeArray6[k]) {
                                                if (value == leisureProviderData.m_LeisureType)
                                                    m_SmallCityLeisure.Get().SetProviderNoResource(entity2);
                                                this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.NotEnoughService, flag, entity2, ref leisureCandidate);
                                                goto IL_0838;
                                            }
                                            float num10 = math.saturate(serviceAvailability / (float)this.m_ServiceDatas[prefab].m_MaxService);
                                            leisureCandidate.m_StoreFillPenalty = math.lerp(this.m_LeisurePathfindParameters.m_StoreFillPenalty.y, this.m_LeisurePathfindParameters.m_StoreFillPenalty.x, num10);
                                            num8 += leisureCandidate.m_StoreFillPenalty;
                                        }
                                        float num11 = nativeArray4[k];
                                        leisureCandidate.m_Occupancy = num11;
                                        if (num11 != -1f) {
                                            if (num11 >= this.m_LeisurePathfindParameters.m_CapacityHardCapMultiplier) {
                                                if (value == leisureProviderData.m_LeisureType)
                                                    m_SmallCityLeisure.Get().SetProviderFull(entity2);
                                                this.Tally(ref fixedList64Bytes, CitizenPathfindSetup.LeisureTargetRejection.Full, flag, entity2, ref leisureCandidate);
                                                goto IL_0838;
                                            }
                                            leisureCandidate.m_ClaimedOccupancy = nativeArray5[k];
                                            leisureCandidate.m_CapacityPenalty = this.m_LeisurePathfindParameters.GetCapacityPenalty(leisureCandidate.m_ClaimedOccupancy);
                                            leisureCandidate.m_ReservedPenalty = this.m_LeisurePathfindParameters.GetReservedPenalty(leisureCandidate.m_ClaimedOccupancy);
                                            num8 += leisureCandidate.m_CapacityPenalty + leisureCandidate.m_ReservedPenalty;
                                        }
                                        leisureCandidate.m_UrgencyFactor = (flag3 ? penaltyUrgencyFactor : penaltyUrgencyFactor2);
                                        num8 += num7 * leisureCandidate.m_UrgencyFactor;
                                        leisureCandidate.m_Penalty = num8;
                                        // Village Life: record eligible exact-type providers before testing path targets.
                                        if (value == leisureProviderData.m_LeisureType)
                                            m_SmallCityLeisure.Get().SetAvailableProviderFound(entity2);
                                        CitizenPathfindSetup.LeisureTargetRejection leisureTargetRejection = ((pathfindTargetSeeker.FindTargets(entity4, num8) > 0) ? CitizenPathfindSetup.LeisureTargetRejection.Accepted : CitizenPathfindSetup.LeisureTargetRejection.NoPathTarget);
                                        this.Tally(ref fixedList64Bytes, leisureTargetRejection, flag, entity2, ref leisureCandidate);
                                    }
                                }
                            }
                        }
                    }
                IL_0838:;
                }
                this.FlushRejections(j, ref fixedList64Bytes);
            }
            nativeArray4.Dispose();
            nativeArray5.Dispose();
            nativeArray6.Dispose();
        }

        private VisitLocationContext BuildVisitLocationContext() {
            return new VisitLocationContext {
                m_LocationVisitors = this.m_LocationVisitors,
                m_RideVisitors = this.m_RideVisitors,
                m_InstalledUpgrades = this.m_InstalledUpgrades,
                m_PropertyRenters = this.m_PropertyRenters,
                m_PrefabRefs = this.m_PrefabRefs,
                m_VisitLocationDatas = this.m_VisitLocationDatas,
                m_AmusementRideDatas = this.m_AmusementRideDatas,
                m_VisitLocationPerCellDatas = this.m_VisitLocationPerCellDatas,
                m_BuildingPrefabDatas = this.m_BuildingPrefabDatas,
                m_BuildingPropertyDatas = this.m_BuildingPropertyDatas,
                m_MixedBuildingCompanyRentPercentage = this.m_EconomyParameters.m_MixedBuildingCompanyRentPercentage
            };
        }

        private void Tally(ref FixedList64Bytes<int> rejections, CitizenPathfindSetup.LeisureTargetRejection outcome, bool trace, Entity citizen, ref LeisureCandidate candidate) {
            int num = rejections[(int)outcome] + 1;
            rejections[(int)outcome] = num;
            if (trace) {
                candidate.m_Outcome = outcome;
                this.m_CandidateQueue.Enqueue(new LeisureCandidateRecord {
                    m_Citizen = citizen,
                    m_Candidate = candidate
                });
            }
        }

        private void FlushRejections(int requestIndex, ref FixedList64Bytes<int> rejections) {
            for (int i = 0; i < rejections.Length; i++) {
                if (rejections[i] != 0) {
                    DebugWatchCounters.Add(this.m_PerRequestRejections, requestIndex * 13 + i, rejections[i]);
                    rejections[i] = 0;
                }
            }
        }

        private void GetPlannableVisits(Entity citizenEntity, out float beforeSleep, out float beforeWork) {
            beforeSleep = 0f;
            beforeWork = 0f;
            Leisure leisure;
            if (!this.m_Leisures.TryGetComponent(citizenEntity, out leisure)) {
                return;
            }
            beforeSleep = this.GetPlannableVisits(leisure.m_LastPossibleFrameSkippingWork);
            beforeWork = this.GetPlannableVisits(leisure.m_LastPossibleFrame);
        }

        private float GetPlannableVisits(uint lastPossibleFrame) {
            if (lastPossibleFrame <= this.m_SimulationFrame) {
                return 0f;
            }
            float num = (lastPossibleFrame - this.m_SimulationFrame) / 60f;
            return this.m_LeisureConfig.GetPlannableVisitCount(num);
        }

        private static bool IsBlockedByAmenityRules(bool citizenInDistrict, bool isAmenityVisit, LeisureType leisureType, bool partOfLeisureDistrict, LeisureProviderData providerData) {
            bool flag = LeisureUtils.IsAmenityLeisureType(providerData.m_LeisureType);
            if (!citizenInDistrict) {
                return partOfLeisureDistrict && (LeisureUtils.IsAmenityLeisureType(leisureType) || flag);
            }
            if (!isAmenityVisit) {
                return flag;
            }
            return !flag;
        }

        void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask) {
            this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
        }

        [ReadOnly]
        public EntityTypeHandle m_EntityType;

        [ReadOnly]
        public ComponentTypeHandle<ServiceAvailable> m_ServiceAvailableType;

        [ReadOnly]
        public ComponentTypeHandle<PrefabRef> m_PrefabType;

        [ReadOnly]
        public ComponentLookup<IndustrialProcessData> m_IndustrialProcessDatas;

        [ReadOnly]
        public ComponentLookup<LeisureProviderData> m_LeisureProviderDatas;

        [ReadOnly]
        public ComponentLookup<ResourceData> m_ResourceDatas;

        [ReadOnly]
        public ComponentLookup<ServiceCompanyData> m_ServiceDatas;

        [ReadOnly]
        public ComponentLookup<Building> m_BuildingDatas;

        [ReadOnly]
        public BufferLookup<Game.Economy.Resources> m_Resources;

        [ReadOnly]
        public BufferLookup<LocationVisitor> m_LocationVisitors;

        [ReadOnly]
        public BufferLookup<RideVisitors> m_RideVisitors;

        [ReadOnly]
        public ComponentLookup<AmusementRideData> m_AmusementRideDatas;

        [ReadOnly]
        public ComponentLookup<Game.Buildings.AmusementRideBuilding> m_RideBuildings;

        [ReadOnly]
        public ComponentLookup<VisitLocationData> m_VisitLocationDatas;

        [ReadOnly]
        public ComponentLookup<VisitLocationPerCellData> m_VisitLocationPerCellDatas;

        [ReadOnly]
        public ComponentLookup<BuildingData> m_BuildingPrefabDatas;

        [ReadOnly]
        public ComponentLookup<BuildingPropertyData> m_BuildingPropertyDatas;

        [ReadOnly]
        public ComponentLookup<PrefabRef> m_PrefabRefs;

        [ReadOnly]
        public BufferLookup<InstalledUpgrade> m_InstalledUpgrades;

        [ReadOnly]
        public ComponentLookup<Citizen> m_CitizenDatas;

        [ReadOnly]
        public ComponentLookup<PropertyRenter> m_PropertyRenters;

        [ReadOnly]
        public ComponentLookup<LeisureState> m_LeisureStates;

        [ReadOnly]
        public ComponentLookup<Leisure> m_Leisures;

        [ReadOnly]
        public ComponentLookup<AreaVisitor> m_AreaVisitors;

        [ReadOnly]
        public ComponentLookup<CurrentBuilding> m_CurrentBuildings;

        [ReadOnly]
        public ComponentLookup<CurrentOverlayDistrict> m_CurrentOverlayDistricts;

        [ReadOnly]
        public ComponentLookup<LeisureDistrict> m_LeisureDistricts;

        [ReadOnly]
        public BufferLookup<VisitedLeisures> m_VisitedLeisures;

        [ReadOnly]
        public NativeHashMap<Entity, CitizenPathfindSetup.LeisureDistrictScore> m_LeisureDistrictScores;

        [ReadOnly]
        public NativeHashMap<Entity, int> m_InboundVisitors;

        [ReadOnly]
        public ResourcePrefabs m_ResourcePrefabs;

        [ReadOnly]
        public LeisurePathfindParametersData m_LeisurePathfindParameters;

        public LeisurePointsContext m_LeisurePoints;

        [ReadOnly]
        public BufferLookup<Efficiency> m_Efficiencies;

        [ReadOnly]
        public ComponentLookup<Owner> m_Owners;

        [ReadOnly]
        public LeisureConfigData m_LeisureConfig;

        [ReadOnly]
        public EconomyParameterData m_EconomyParameters;

        public PathfindSetupSystem.SetupData m_SetupData;

        public int m_LeisureSystemUpdateInterval;

        public uint m_SimulationFrame;

        [ReadOnly]
        public NativeArray<int> m_PerRequestRejections;

        public bool m_TraceCandidates;

        [ReadOnly]
        public BufferLookup<LeisureCandidate> m_LeisureCandidates;

        [NativeDisableContainerSafetyRestriction]
        public NativeQueue<LeisureCandidateRecord>.ParallelWriter m_CandidateQueue;

        public LeisureServiceUseContext m_ServiceUseContext;

        private const float kOccupancyNone = -1f;

        // Village Life fields (initialize in the scheduling patch).
        public SmallCity<SCLeisure> m_SmallCityLeisure;
        public EntityCommandBuffer.ParallelWriter m_CommandBuffer;
        [ReadOnly]
        public ComponentLookup<CompanyData> m_CompanyDatas;

        [BurstCompile]
        public struct SummariseLeisureNoTargetJob : IJob {
            public void Execute() {
                int num = 13;
                for (int i = 0; i < this.m_RequestCount; i++) {
                    int num2 = i * num;
                    bool flag = this.m_PerRequestRejections[num2] != 0;
                    for (int j = 0; j < num; j++) {
                        ref NativeArray<int> ptr = ref this.m_RejectionCounters;
                        int num3 = j;
                        ptr[num3] += this.m_PerRequestRejections[num2 + j];
                        if (!flag) {
                            ptr = ref this.m_NoTargetCounters;
                            num3 = j;
                            ptr[num3] += this.m_PerRequestRejections[num2 + j];
                        }
                        this.m_PerRequestRejections[num2 + j] = 0;
                    }
                    if (!flag) {
                        int num3 = this.m_NoTargetCounters[0] + 1;
                        this.m_NoTargetCounters[0] = num3;
                    }
                }
            }

            public int m_RequestCount;

            public NativeArray<int> m_PerRequestRejections;

            public NativeArray<int> m_RejectionCounters;

            public NativeArray<int> m_NoTargetCounters;
        }

        public struct LeisureCandidateRecord {
            public Entity m_Citizen;

            public LeisureCandidate m_Candidate;
        }

        [BurstCompile]
        public struct CollectLeisureCandidatesJob : IJob {
            public void Execute() {
                LeisureCandidateRecord leisureCandidateRecord;
                while (this.m_CandidateQueue.TryDequeue(out leisureCandidateRecord)) {
                    DynamicBuffer<LeisureCandidate> dynamicBuffer;
                    if (this.m_LeisureCandidates.TryGetBuffer(leisureCandidateRecord.m_Citizen, out dynamicBuffer)) {
                        dynamicBuffer.Add(leisureCandidateRecord.m_Candidate);
                    }
                }
            }

            public NativeQueue<LeisureCandidateRecord> m_CandidateQueue;

            public BufferLookup<LeisureCandidate> m_LeisureCandidates;
        }

        [BurstCompile]
        public struct BuildLeisureDistrictScoreCacheJob : IJob {
            public void Execute() {
                for (int i = 0; i < this.m_Districts.Length; i++) {
                    Entity entity = this.m_Districts[i];
                    LeisureDistrict leisureDistrict;
                    if (this.m_LeisureDistricts.TryGetComponent(entity, out leisureDistrict)) {
                        int num = 0;
                        DynamicBuffer<Policy> dynamicBuffer;
                        if (this.m_Policies.TryGetBuffer(entity, out dynamicBuffer)) {
                            num = OverlayDistrictUtils.CalculateEntryFee(dynamicBuffer, in this.m_LeisureConfig, in this.m_LeisureDistrictConfig, in this.m_ParkTierDatas);
                        }
                        float num2 = 0f;
                        DynamicBuffer<LeisureDistrictReview> dynamicBuffer2;
                        if (num > 0 && this.m_LeisureDistrictReviews.TryGetBuffer(entity, out dynamicBuffer2) && dynamicBuffer2.Length > 0) {
                            float num3 = 0f;
                            for (int j = 0; j < dynamicBuffer2.Length; j++) {
                                num3 += dynamicBuffer2[j].m_Score;
                            }
                            float num4 = math.saturate(num3 / (float)dynamicBuffer2.Length / 5f);
                            num2 = math.lerp(this.m_Parameters.m_DistrictReviewPenalty.y, this.m_Parameters.m_DistrictReviewPenalty.x, num4);
                        }
                        this.m_Scores[entity] = new CitizenPathfindSetup.LeisureDistrictScore {
                            m_ReviewPenalty = num2,
                            m_EntryFee = num,
                            m_PointsPerVisit = leisureDistrict.m_PointsPerVisit,
                            m_ProviderCount = leisureDistrict.m_ProviderCount
                        };
                    }
                }
            }

            [ReadOnly]
            public NativeArray<Entity> m_Districts;

            [ReadOnly]
            public ComponentLookup<LeisureDistrict> m_LeisureDistricts;

            [ReadOnly]
            public BufferLookup<LeisureDistrictReview> m_LeisureDistrictReviews;

            [ReadOnly]
            public BufferLookup<Policy> m_Policies;

            [ReadOnly]
            public ComponentLookup<ParkTierData> m_ParkTierDatas;

            public LeisureConfigData m_LeisureConfig;

            public LeisureDistrictConfigData m_LeisureDistrictConfig;

            public LeisurePathfindParametersData m_Parameters;

            public NativeHashMap<Entity, CitizenPathfindSetup.LeisureDistrictScore> m_Scores;
        }

        [BurstCompile]
        public struct BuildInboundVisitorCacheJob : IJob {
            public void Execute() {
                this.m_InboundVisitors.Clear();
                for (int i = 0; i < this.m_Chunks.Length; i++) {
                    ArchetypeChunk archetypeChunk = this.m_Chunks[i];
                    NativeArray<Leisure> nativeArray = archetypeChunk.GetNativeArray<Leisure>(ref this.m_LeisureType);
                    NativeArray<CurrentBuilding> nativeArray2 = archetypeChunk.GetNativeArray<CurrentBuilding>(ref this.m_CurrentBuildingType);
                    bool flag = archetypeChunk.Has<CurrentBuilding>(ref this.m_CurrentBuildingType);
                    bool flag2 = archetypeChunk.Has<CurrentVisit>(ref this.m_CurrentVisitType);
                    for (int j = 0; j < nativeArray.Length; j++) {
                        Leisure leisure = nativeArray[j];
                        if (!(leisure.m_TargetAgent == Entity.Null)) {
                            Entity visitLocation = LeisureUtils.GetVisitLocation(leisure.m_TargetAgent, ref this.m_PropertyRenters);
                            if (this.m_LocationVisitors.HasBuffer(visitLocation)) {
                                if (flag) {
                                    if (nativeArray2[j].m_CurrentBuilding == visitLocation) {
                                        goto IL_00F5;
                                    }
                                } else if (flag2 && archetypeChunk.IsComponentEnabled<CurrentVisit>(ref this.m_CurrentVisitType, j)) {
                                    goto IL_00F5;
                                }
                                int num;
                                this.m_InboundVisitors.TryGetValue(visitLocation, out num);
                                this.m_InboundVisitors[visitLocation] = num + 1;
                            }
                        }
                    IL_00F5:;
                    }
                }
            }

            [ReadOnly]
            public NativeList<ArchetypeChunk> m_Chunks;

            [ReadOnly]
            public ComponentTypeHandle<Leisure> m_LeisureType;

            [ReadOnly]
            public ComponentTypeHandle<CurrentBuilding> m_CurrentBuildingType;

            [ReadOnly]
            public ComponentTypeHandle<CurrentVisit> m_CurrentVisitType;

            [ReadOnly]
            public BufferLookup<LocationVisitor> m_LocationVisitors;

            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;

            public NativeHashMap<Entity, int> m_InboundVisitors;
        }
    }
}

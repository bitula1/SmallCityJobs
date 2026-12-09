using Colossal.Entities;
using Game.Agents;
using Game.Areas;
using Game.Citizens;
using Game.Common;
using Game.Policies;
using Unity.Collections;
using Unity.Mathematics;
using HarmonyLib;
using Game.Simulation;
using Game.Pathfind;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Reflection;
using Unity.Jobs;
using System;
using Unity.Entities;
using Game.City;
using Game.Companies;
using Game.Prefabs;
using Game.Economy;
using Game.Buildings;
using Game;
using BitulaMod.Components;
using BitulaMod.SmallCity;

namespace BitulaMod {
    [HarmonyPatch]
    public static class PathfindSetupSystemPatch {
        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityTypeHandle> EntityType =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityTypeHandle>("m_EntityType");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentTypeHandle<FreeWorkplaces>> FreeWorkplaceType =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentTypeHandle<FreeWorkplaces>>("m_FreeWorkplaceType");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentTypeHandle<WorkProvider>> WorkProviderType =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentTypeHandle<WorkProvider>>("m_WorkProviderType");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentTypeHandle<CityServiceUpkeep>> CityServiceType =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentTypeHandle<CityServiceUpkeep>>("m_CityServiceType");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<Game.Objects.OutsideConnection>> OutsideConnections =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<Game.Objects.OutsideConnection>>("m_OutsideConnections");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityQuery> FreeWorkplaceQuery =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityQuery>("m_FreeWorkplaceQuery");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentTypeHandle<ServiceAvailable>> ServiceAvailableType =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentTypeHandle<ServiceAvailable>>("m_ServiceAvailableType");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentTypeHandle<PrefabRef>> PrefabType =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentTypeHandle<PrefabRef>>("m_PrefabRefType");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<IndustrialProcessData>> IndustrialProcessDatas =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<IndustrialProcessData>>("m_IndustrialProcessDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<LeisureProviderData>> LeisureProviderDatas =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<LeisureProviderData>>("m_LeisureProviderDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<ResourceData>> ResourceDatas =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<ResourceData>>("m_ResourceDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<ServiceCompanyData>> ServiceDatas =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<ServiceCompanyData>>("m_ServiceDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<Building>> BuildingDatas =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<Building>>("m_BuildingDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, BufferLookup<Game.Economy.Resources>> ResourcesLookup =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, BufferLookup<Game.Economy.Resources>>("m_Resources");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityQuery> LeisureProviderQuery =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityQuery>("m_LeisureProviderQuery");

        // Additional 1.7 leisure scheduling fields.
        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentTypeHandle<Leisure>> LeisureTypeField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentTypeHandle<Leisure>>("m_LeisureType");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentTypeHandle<CurrentBuilding>> CurrentBuildingTypeField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentTypeHandle<CurrentBuilding>>("m_CurrentBuildingType");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentTypeHandle<CurrentVisit>> CurrentVisitTypeField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentTypeHandle<CurrentVisit>>("m_CurrentVisitType");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, BufferLookup<LocationVisitor>> LocationVisitorsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, BufferLookup<LocationVisitor>>("m_LocationVisitors");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, BufferLookup<RideVisitors>> RideVisitorsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, BufferLookup<RideVisitors>>("m_RideVisitors");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<AmusementRideData>> AmusementRideDatasField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<AmusementRideData>>("m_AmusementRideDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<Game.Buildings.AmusementRideBuilding>> RideBuildingsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<Game.Buildings.AmusementRideBuilding>>("m_RideBuildings");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<VisitLocationData>> VisitLocationDatasField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<VisitLocationData>>("m_VisitLocationDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<VisitLocationPerCellData>> VisitLocationPerCellDatasField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<VisitLocationPerCellData>>("m_VisitLocationPerCellDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<BuildingData>> PrefabBuildingDatasField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<BuildingData>>("m_PrefabBuildingDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<BuildingPropertyData>> BuildingPropertiesField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<BuildingPropertyData>>("m_BuildingProperties");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, BufferLookup<InstalledUpgrade>> InstalledUpgradesField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, BufferLookup<InstalledUpgrade>>("m_InstalledUpgrades");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<Citizen>> CitizenDatasField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<Citizen>>("m_CitizenDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<LeisureState>> LeisureStatesField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<LeisureState>>("m_LeisureStates");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<Leisure>> LeisuresField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<Leisure>>("m_Leisures");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<AreaVisitor>> AreaVisitorsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<AreaVisitor>>("m_AreaVisitors");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<CurrentBuilding>> CurrentBuildingsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<CurrentBuilding>>("m_CurrentBuildings");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<CurrentOverlayDistrict>> CurrentOverlayDistrictsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<CurrentOverlayDistrict>>("m_CurrentOverlayDistricts");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<LeisureDistrict>> LeisureDistrictsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<LeisureDistrict>>("m_LeisureDistricts");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, BufferLookup<LeisureDistrictReview>> LeisureDistrictReviewsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, BufferLookup<LeisureDistrictReview>>("m_LeisureDistrictReviews");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, BufferLookup<Efficiency>> EfficienciesField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, BufferLookup<Efficiency>>("m_Efficiencies");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<Owner>> OwnersField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<Owner>>("m_Owners");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, BufferLookup<Policy>> PoliciesField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, BufferLookup<Policy>>("m_Policies");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<ParkTierData>> ParkTierDatasField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<ParkTierData>>("m_ParkTierDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, BufferLookup<VisitedLeisures>> VisitedLeisuresField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, BufferLookup<VisitedLeisures>>("m_VisitedLeisures");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, BufferLookup<LeisureCandidate>> LeisureCandidatesField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, BufferLookup<LeisureCandidate>>("m_LeisureCandidates");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<WorkProvider>> WorkProvidersField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<WorkProvider>>("m_WorkProviders");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<WorkplaceData>> WorkplaceDatasField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<WorkplaceData>>("m_WorkplaceDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<SpawnableBuildingData>> SpawnableDatasField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<SpawnableBuildingData>>("m_SpawnableDatas");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<PrefabRef>> PrefabsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<PrefabRef>>("m_Prefabs");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<PropertyRenter>> PropertyRentersField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<PropertyRenter>>("m_PropertyRenters");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ComponentLookup<CompanyData>> CompaniesField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ComponentLookup<CompanyData>>("m_Companies");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityQuery> LeisureCandidateQueryField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityQuery>("m_LeisureCandidateQuery");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityQuery> LeisurePathfindParameterQueryField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityQuery>("m_LeisurePathfindParameterQuery");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityQuery> LeisureConfigQueryField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityQuery>("m_LeisureConfigQuery");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityQuery> LeisureDistrictConfigQueryField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityQuery>("m_LeisureDistrictConfigQuery");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityQuery> EconomyParameterQueryField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityQuery>("m_EconomyParameterQuery");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityQuery> LeisureDistrictQueryField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityQuery>("m_LeisureDistrictQuery");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, EntityQuery> LeisureTravelerQueryField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, EntityQuery>("m_LeisureTravelerQuery");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, NativeHashMap<Entity, int>> InboundVisitorsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, NativeHashMap<Entity, int>>("m_InboundVisitors");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, JobHandle> InboundVisitorDepsField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, JobHandle>("m_InboundVisitorDeps");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, ResourceSystem> ResourceSystemField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, ResourceSystem>("m_ResourceSystem");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, LeisureSystem> LeisureSystemField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, LeisureSystem>("m_LeisureSystem");

        private static readonly AccessTools.StructFieldRef<CitizenPathfindSetup, SimulationSystem> SimulationSystemField =
            AccessTools.StructFieldRefAccess<CitizenPathfindSetup, SimulationSystem>("m_SimulationSystem");

        private static readonly MethodInfo GetComponentLookupMethod = AccessTools.Method(typeof(SystemBase), "GetComponentLookup",
            new Type[] { typeof(bool) });
        [HarmonyTargetMethod]
        public static MethodBase TargetMethod() {
            return AccessTools.Method(
                typeof(PathfindSetupSystem),
                "FindTargets",
                new Type[] {
            typeof(SetupTargetType),
            typeof(PathfindSetupSystem.SetupData).MakeByRefType()
                });
        }

        private static ComponentLookup<T> GetComponentLookup<T>(PathfindSetupSystem system, bool isReadOnly) where T : unmanaged, IComponentData {
            MethodInfo genericMethod =
                GetComponentLookupMethod.MakeGenericMethod(typeof(T));

            return (ComponentLookup<T>)genericMethod.Invoke(
                system,
                new object[] { isReadOnly });
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            List<CodeInstruction> codes = new List<CodeInstruction>(instructions);

            MethodInfo originalJobSeeker = AccessTools.Method(
                typeof(CitizenPathfindSetup),
                nameof(CitizenPathfindSetup.SetupJobSeekerTo),
                new Type[] {
                    typeof(PathfindSetupSystem),
                    typeof(PathfindSetupSystem.SetupData),
                    typeof(JobHandle)
            });

            MethodInfo replacementJobSeeker = AccessTools.Method(
                typeof(PathfindSetupSystemPatch),
                nameof(SetupJobSeekerToBridge));

            MethodInfo originalLeisure = AccessTools.Method(
                typeof(CitizenPathfindSetup),
                nameof(CitizenPathfindSetup.SetupLeisureTarget),
                new Type[] {
                typeof(PathfindSetupSystem),
                typeof(PathfindSetupSystem.SetupData),
                typeof(NativeArray<int>),
                typeof(NativeArray<int>),
                typeof(NativeArray<int>),
                typeof(JobHandle)
                });

            MethodInfo replacementLeisure = AccessTools.Method(
                typeof(PathfindSetupSystemPatch),
                nameof(SetupLeisureTargetBridge));

            int jobSeekerReplaced = 0;
            int leisureReplaced = 0;

            for (int i = 0; i < codes.Count; i++) {

                if (codes[i].opcode != OpCodes.Call ||
                    codes[i].operand is not MethodInfo method)
                    continue;

                if (method == originalJobSeeker) {
                    codes[i].operand = replacementJobSeeker;
                    jobSeekerReplaced++;
                } else if (method == originalLeisure) {
                    codes[i].operand = replacementLeisure;
                    leisureReplaced++;
                }
            }

            Mod.log.Info(
                $"Harmony replaced {jobSeekerReplaced} SetupJobSeekerTo call(s) and " +
                $"{leisureReplaced} SetupLeisureTarget call(s)");

            return codes;
        }

        public static JobHandle SetupJobSeekerToBridge(
           ref CitizenPathfindSetup setup,
           PathfindSetupSystem system,
           PathfindSetupSystem.SetupData setupData,
           JobHandle inputDeps) {

            ref EntityTypeHandle entityType = ref EntityType(ref setup);
            ref ComponentTypeHandle<FreeWorkplaces> freeWorkplaceType = ref FreeWorkplaceType(ref setup);
            ref ComponentTypeHandle<WorkProvider> workProviderType = ref WorkProviderType(ref setup);
            ref ComponentTypeHandle<CityServiceUpkeep> cityServiceType = ref CityServiceType(ref setup);
            ref ComponentLookup<Game.Objects.OutsideConnection> outsideConnections = ref OutsideConnections(ref setup);
            ref EntityQuery freeWorkplaceQuery = ref FreeWorkplaceQuery(ref setup);

            entityType.Update(system);
            freeWorkplaceType.Update(system);
            workProviderType.Update(system);
            cityServiceType.Update(system);
            outsideConnections.Update(system);

            ComponentLookup<CmpSmallCityJobs> smallCitySearch = GetComponentLookup<CmpSmallCityJobs>(system, true);

            return new SetupJobSeekerToJob {
                m_EntityType = entityType,
                m_FreeWorkplaceType = freeWorkplaceType,
                m_WorkProviderType = workProviderType,
                m_CityServiceType = cityServiceType,
                m_OutsideConnections = outsideConnections,
                m_SetupData = setupData,
                m_SmallCitySearch = smallCitySearch,
            }.ScheduleParallel(freeWorkplaceQuery, inputDeps);
        }

        public static JobHandle SetupLeisureTargetBridge(ref CitizenPathfindSetup setup, PathfindSetupSystem system, PathfindSetupSystem.SetupData setupData, NativeArray<int> rejectionCounters, NativeArray<int> perRequestRejections, NativeArray<int> noTargetCounters, JobHandle inputDeps) {
            EntityType(ref setup).Update(system);
            LeisureTypeField(ref setup).Update(system);
            CurrentBuildingTypeField(ref setup).Update(system);
            CurrentVisitTypeField(ref setup).Update(system);
            ServiceAvailableType(ref setup).Update(system);
            PrefabType(ref setup).Update(system);
            LeisureProviderDatas(ref setup).Update(system);
            ResourcesLookup(ref setup).Update(system);
            IndustrialProcessDatas(ref setup).Update(system);
            ResourceDatas(ref setup).Update(system);
            ServiceDatas(ref setup).Update(system);
            BuildingDatas(ref setup).Update(system);
            LocationVisitorsField(ref setup).Update(system);
            RideVisitorsField(ref setup).Update(system);
            AmusementRideDatasField(ref setup).Update(system);
            RideBuildingsField(ref setup).Update(system);
            VisitLocationDatasField(ref setup).Update(system);
            VisitLocationPerCellDatasField(ref setup).Update(system);
            PrefabBuildingDatasField(ref setup).Update(system);
            BuildingPropertiesField(ref setup).Update(system);
            InstalledUpgradesField(ref setup).Update(system);
            CitizenDatasField(ref setup).Update(system);
            LeisureStatesField(ref setup).Update(system);
            LeisuresField(ref setup).Update(system);
            AreaVisitorsField(ref setup).Update(system);
            CurrentBuildingsField(ref setup).Update(system);
            CurrentOverlayDistrictsField(ref setup).Update(system);
            LeisureDistrictsField(ref setup).Update(system);
            LeisureDistrictReviewsField(ref setup).Update(system);
            EfficienciesField(ref setup).Update(system);
            OwnersField(ref setup).Update(system);
            PoliciesField(ref setup).Update(system);
            ParkTierDatasField(ref setup).Update(system);
            VisitedLeisuresField(ref setup).Update(system);
            LeisureCandidatesField(ref setup).Update(system);
            WorkProvidersField(ref setup).Update(system);
            WorkplaceDatasField(ref setup).Update(system);
            SpawnableDatasField(ref setup).Update(system);
            PrefabsField(ref setup).Update(system);
            PropertyRentersField(ref setup).Update(system);
            CompaniesField(ref setup).Update(system);
            EndFrameBarrier endFrameBarrier = system.World.GetOrCreateSystemManaged<EndFrameBarrier>();
            EntityCommandBuffer.ParallelWriter commandBuffer = endFrameBarrier.CreateCommandBuffer().AsParallelWriter();
            SmallCity<SCLeisure> smallCityLeisure = SmallCity<SCLeisure>.Create(ref system.CheckedStateRef, commandBuffer);

            bool flag = !LeisureCandidateQueryField(ref setup).IsEmptyIgnoreFilter;
            NativeQueue<BitulaMod.SetupLeisureTargetJob.LeisureCandidateRecord> nativeQueue = (flag ? new NativeQueue<BitulaMod.SetupLeisureTargetJob.LeisureCandidateRecord>(Allocator.TempJob) : default(NativeQueue<BitulaMod.SetupLeisureTargetJob.LeisureCandidateRecord>));
            LeisurePathfindParametersData singleton = LeisurePathfindParameterQueryField(ref setup).GetSingleton<LeisurePathfindParametersData>();
            LeisureConfigData singleton2 = LeisureConfigQueryField(ref setup).GetSingleton<LeisureConfigData>();
            LeisureDistrictConfigData leisureDistrictConfigData;
            LeisureDistrictConfigQueryField(ref setup).TryGetSingleton<LeisureDistrictConfigData>(out leisureDistrictConfigData);
            EconomyParameterData singleton3 = EconomyParameterQueryField(ref setup).GetSingleton<EconomyParameterData>();
            NativeArray<Entity> nativeArray = LeisureDistrictQueryField(ref setup).ToEntityArray(Allocator.TempJob);
            int num = math.max(1, nativeArray.Length);
            NativeHashMap<Entity, CitizenPathfindSetup.LeisureDistrictScore> nativeHashMap = new NativeHashMap<Entity, CitizenPathfindSetup.LeisureDistrictScore>(num, Allocator.TempJob);
            JobHandle jobHandle = new BitulaMod.SetupLeisureTargetJob.BuildLeisureDistrictScoreCacheJob {
                m_Districts = nativeArray,
                m_LeisureDistricts = LeisureDistrictsField(ref setup),
                m_LeisureDistrictReviews = LeisureDistrictReviewsField(ref setup),
                m_Policies = PoliciesField(ref setup),
                m_ParkTierDatas = ParkTierDatasField(ref setup),
                m_LeisureConfig = singleton2,
                m_LeisureDistrictConfig = leisureDistrictConfigData,
                m_Parameters = singleton,
                m_Scores = nativeHashMap
            }.Schedule(inputDeps);
            JobHandle jobHandle2;
            NativeList<ArchetypeChunk> nativeList = LeisureTravelerQueryField(ref setup).ToArchetypeChunkListAsync(Allocator.TempJob, out jobHandle2);
            JobHandle jobHandle3 = new BitulaMod.SetupLeisureTargetJob.BuildInboundVisitorCacheJob {
                m_Chunks = nativeList,
                m_LeisureType = LeisureTypeField(ref setup),
                m_CurrentBuildingType = CurrentBuildingTypeField(ref setup),
                m_CurrentVisitType = CurrentVisitTypeField(ref setup),
                m_LocationVisitors = LocationVisitorsField(ref setup),
                m_PropertyRenters = PropertyRentersField(ref setup),
                m_InboundVisitors = InboundVisitorsField(ref setup)
            }.Schedule(JobHandle.CombineDependencies(inputDeps, jobHandle2, InboundVisitorDepsField(ref setup)));
            jobHandle = JobHandle.CombineDependencies(jobHandle, jobHandle3);
            var leisureJob = new BitulaMod.SetupLeisureTargetJob {
                m_SmallCityLeisure = smallCityLeisure,
                m_CommandBuffer = commandBuffer,
                m_CompanyDatas = CompaniesField(ref setup),
                m_EntityType = EntityType(ref setup),
                m_ServiceAvailableType = ServiceAvailableType(ref setup),
                m_PrefabType = PrefabType(ref setup),
                m_LeisureProviderDatas = LeisureProviderDatas(ref setup),
                m_Resources = ResourcesLookup(ref setup),
                m_IndustrialProcessDatas = IndustrialProcessDatas(ref setup),
                m_ResourceDatas = ResourceDatas(ref setup),
                m_ServiceDatas = ServiceDatas(ref setup),
                m_BuildingDatas = BuildingDatas(ref setup),
                m_LocationVisitors = LocationVisitorsField(ref setup),
                m_RideVisitors = RideVisitorsField(ref setup),
                m_AmusementRideDatas = AmusementRideDatasField(ref setup),
                m_RideBuildings = RideBuildingsField(ref setup),
                m_VisitLocationDatas = VisitLocationDatasField(ref setup),
                m_VisitLocationPerCellDatas = VisitLocationPerCellDatasField(ref setup),
                m_BuildingPrefabDatas = PrefabBuildingDatasField(ref setup),
                m_BuildingPropertyDatas = BuildingPropertiesField(ref setup),
                m_PrefabRefs = PrefabsField(ref setup),
                m_InstalledUpgrades = InstalledUpgradesField(ref setup),
                m_CitizenDatas = CitizenDatasField(ref setup),
                m_PropertyRenters = PropertyRentersField(ref setup),
                m_LeisureStates = LeisureStatesField(ref setup),
                m_Leisures = LeisuresField(ref setup),
                m_AreaVisitors = AreaVisitorsField(ref setup),
                m_CurrentBuildings = CurrentBuildingsField(ref setup),
                m_CurrentOverlayDistricts = CurrentOverlayDistrictsField(ref setup),
                m_LeisureDistricts = LeisureDistrictsField(ref setup),
                m_VisitedLeisures = VisitedLeisuresField(ref setup),
                m_LeisureDistrictScores = nativeHashMap,
                m_InboundVisitors = InboundVisitorsField(ref setup),
                m_ResourcePrefabs = ResourceSystemField(ref setup).GetPrefabs(),
                m_LeisurePathfindParameters = singleton,
                m_LeisurePoints = LeisurePointsContext.Create(system, in singleton2),
                m_Efficiencies = EfficienciesField(ref setup),
                m_Owners = OwnersField(ref setup),
                m_LeisureConfig = singleton2,
                m_EconomyParameters = singleton3,
                m_SetupData = setupData,
                m_LeisureSystemUpdateInterval = LeisureSystemField(ref setup).GetUpdateInterval(SystemUpdatePhase.GameSimulation),
                m_SimulationFrame = SimulationSystemField(ref setup).frameIndex,
                m_PerRequestRejections = perRequestRejections,
                m_TraceCandidates = flag,
                m_LeisureCandidates = LeisureCandidatesField(ref setup),
                m_CandidateQueue = (flag ? nativeQueue.AsParallelWriter() : default(NativeQueue<BitulaMod.SetupLeisureTargetJob.LeisureCandidateRecord>.ParallelWriter)),
                m_ServiceUseContext = new LeisureServiceUseContext {
                    m_WorkProviders = WorkProvidersField(ref setup),
                    m_WorkplaceDatas = WorkplaceDatasField(ref setup),
                    m_ProcessDatas = IndustrialProcessDatas(ref setup),
                    m_SpawnableBuildingDatas = SpawnableDatasField(ref setup),
                    m_ResourceDatas = ResourceDatas(ref setup),
                    m_ResourcePrefabs = ResourceSystemField(ref setup).GetPrefabs(),
                    m_EconomyParameters = singleton3
                }
            };
            JobHandle jobHandle4 = leisureJob.ScheduleParallelByRef(LeisureProviderQuery(ref setup), jobHandle);
            SmallCity<SCLeisure>.AddProducer(ref system.CheckedStateRef, jobHandle4);
            endFrameBarrier.AddJobHandleForProducer(jobHandle4);
            if (flag) {
                jobHandle4 = new BitulaMod.SetupLeisureTargetJob.CollectLeisureCandidatesJob {
                    m_CandidateQueue = nativeQueue,
                    m_LeisureCandidates = LeisureCandidatesField(ref setup)
                }.Schedule(jobHandle4);
                nativeQueue.Dispose(jobHandle4);
            }
            jobHandle4 = new BitulaMod.SetupLeisureTargetJob.SummariseLeisureNoTargetJob {
                m_RequestCount = setupData.Length,
                m_PerRequestRejections = perRequestRejections,
                m_RejectionCounters = rejectionCounters,
                m_NoTargetCounters = noTargetCounters
            }.Schedule(jobHandle4);
            nativeArray.Dispose(jobHandle4);
            nativeHashMap.Dispose(jobHandle4);
            nativeList.Dispose(jobHandle4);
            InboundVisitorDepsField(ref setup) = jobHandle4;
            ResourceSystemField(ref setup).AddPrefabsReader(jobHandle4);
            return jobHandle4;
        }
    }
}

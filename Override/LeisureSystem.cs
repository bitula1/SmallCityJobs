using System;
using System.Runtime.CompilerServices;
using Colossal.Entities;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game.Agents;
using Game.Areas;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Debug;
using Game.Economy;
using Game.Events;
using Game.Net;
using Game.Objects;
using Game.Pathfind;
using Game.Policies;
using Game.Prefabs;
using Game.Reflection;
using Game.Routes;
using Game.Serialization;
using Game.Tools;
using Game.Vehicles;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Entities.Internal;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Scripting;

using Game;
using Game.Simulation;
using BitulaMod.Components;
using BitulaMod.SmallCity;
using BitulaMod.Config;

namespace BitulaMod.Override
{
	public partial class LeisureSystem : GameSystemBase, IPreDeserialize
	{
		public override int GetUpdateInterval(SystemUpdatePhase phase)
		{
			return 262144 / LeisureSystem.kUpdatePerDay;
		}
		public static float GetRoundsPerCitizenUpdate(in LeisureConfigData leisureConfig)
		{
			return LeisureSystem.kCitizenUpdateSeconds / math.max(1f, leisureConfig.m_VisitDuration);
		}
		public static float GetLeaveChancePerCitizenUpdate(float leaveChancePerRound, in LeisureConfigData leisureConfig)
		{
			return 1f - math.pow(1f - leaveChancePerRound, LeisureSystem.GetRoundsPerCitizenUpdate(in leisureConfig));
		}
		public static float GetCitizenUpdatesPerDay()
		{
			return (float)LeisureSystem.kUpdatePerDay / 16f;
		}
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_EndFrameBarrier = base.World.GetOrCreateSystemManaged<EndFrameBarrier>();
			this.m_PathFindSetupSystem = base.World.GetOrCreateSystemManaged<PathfindSetupSystem>();
			this.m_TimeSystem = base.World.GetOrCreateSystemManaged<TimeSystem>();
			this.m_ResourceSystem = base.World.GetOrCreateSystemManaged<ResourceSystem>();
			this.m_ClimateSystem = base.World.GetOrCreateSystemManaged<ClimateSystem>();
			this.m_AddMeetingSystem = base.World.GetOrCreateSystemManaged<AddMeetingSystem>();
			this.m_CityProductionStatisticSystem = base.World.GetOrCreateSystemManaged<CityProductionStatisticSystem>();
			this.m_CityConfigurationSystem = base.World.GetOrCreateSystemManaged<CityConfigurationSystem>();
			this.m_AreaVisitorEventSystem = base.World.GetOrCreateSystemManaged<AreaVisitorEventSystem>();
			this.m_LeisureContributionSystem = base.World.GetOrCreateSystemManaged<LeisureContributionSystem>();
			this.m_PersonalCarSelectData = new PersonalCarSelectData(this);
			this.m_EconomyParameterQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<EconomyParameterData>() });
			this.m_LeisureParameterQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<LeisureParametersData>() });
			this.m_LeisureQuery = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadWrite<Citizen>(),
				ComponentType.ReadWrite<Leisure>(),
				ComponentType.ReadWrite<TripNeeded>(),
				ComponentType.ReadWrite<CurrentBuilding>(),
				ComponentType.Exclude<HealthProblem>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>()
			});
			this.m_ResidentPrefabQuery = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadOnly<ObjectData>(),
				ComponentType.ReadOnly<HumanData>(),
				ComponentType.ReadOnly<ResidentData>(),
				ComponentType.ReadOnly<PrefabData>()
			});
			this.m_TimeDataQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<TimeData>() });
			this.m_PopulationQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<Population>() });
			this.m_CarPrefabQuery = base.GetEntityQuery(new EntityQueryDesc[] { PersonalCarSelectData.GetEntityQueryDesc() });
			this.m_PathfindTypes = new ComponentTypeSet(ComponentType.ReadWrite<PathInformation>(), ComponentType.ReadWrite<PathElement>());
			this.m_LeisureQueue = new NativeQueue<LeisureEvent>(Allocator.Persistent);
			this.m_RequestedLeisureTypes = new NativeArray<int>(15, Allocator.Persistent, NativeArrayOptions.ClearMemory);
			this.m_ResultLeisureTypes = new NativeArray<int>(15, Allocator.Persistent, NativeArrayOptions.ClearMemory);
			this.m_SearchOutcomes = new NativeArray<int>(6, Allocator.Persistent, NativeArrayOptions.ClearMemory);
			this.m_SearchTargetAvailability = new NativeArray<int>(Enum.GetValues(typeof(PathTargetAvailability)).Length, Allocator.Persistent, NativeArrayOptions.ClearMemory);
			this.m_OutsideSearchTargetAvailability = new NativeArray<int>(Enum.GetValues(typeof(PathTargetAvailability)).Length, Allocator.Persistent, NativeArrayOptions.ClearMemory);
			this.m_TripPriorityParametersQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<TripPriorityParametersData>() });
			this.m_LeisureAreaVisitorArchetype = base.EntityManager.CreateArchetype(new ComponentType[]
			{
				ComponentType.ReadWrite<Visitor>(),
				ComponentType.ReadWrite<LeisureState>(),
				ComponentType.ReadWrite<VisitedLeisures>()
			});
			base.RequireForUpdate(this.m_LeisureQuery);
			base.RequireForUpdate(this.m_EconomyParameterQuery);
			base.RequireForUpdate(this.m_LeisureParameterQuery);
			base.RequireForUpdate(this.m_TripPriorityParametersQuery);
			base.RequireForUpdate<LeisurePathfindParametersData>();
		}
		public void PreDeserialize(Context context)
		{
			this.m_WriteDeps.Complete();
			DebugWatchCounters.Clear(this.m_RequestedLeisureTypes);
			DebugWatchCounters.Clear(this.m_ResultLeisureTypes);
			DebugWatchCounters.Clear(this.m_SearchOutcomes);
			DebugWatchCounters.Clear(this.m_SearchTargetAvailability);
			DebugWatchCounters.Clear(this.m_OutsideSearchTargetAvailability);
		}
		[Preserve]
		protected override void OnDestroy()
		{
			this.m_LeisureQueue.Dispose();
			this.m_RequestedLeisureTypes.Dispose();
			this.m_ResultLeisureTypes.Dispose();
			this.m_SearchOutcomes.Dispose();
			this.m_SearchTargetAvailability.Dispose();
			this.m_OutsideSearchTargetAvailability.Dispose();
			base.OnDestroy();
		}
		[Preserve]
		protected override void OnUpdate()
		{
			uint updateFrameWithInterval = SimulationUtils.GetUpdateFrameWithInterval(this.m_SimulationSystem.frameIndex, (uint)this.GetUpdateInterval(SystemUpdatePhase.GameSimulation), 16);
			float value = this.m_ClimateSystem.precipitation.value;
			LeisureConfigData singleton = this.__query_1191949483_0.GetSingleton<LeisureConfigData>();
			JobHandle jobHandle;
			this.m_PersonalCarSelectData.PreUpdate(this, this.m_CityConfigurationSystem, this.m_CarPrefabQuery, Allocator.TempJob, out jobHandle);
			LeisureDistrictConfigData leisureDistrictConfigData;
			this.__query_1191949483_1.TryGetSingleton<LeisureDistrictConfigData>(out leisureDistrictConfigData);
			LeisureSystem.LeisureJob leisureJob = default(LeisureSystem.LeisureJob);
			leisureJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			leisureJob.m_LeisureType = InternalCompilerInterface.GetComponentTypeHandle<Leisure>(ref this.__TypeHandle.__Game_Citizens_Leisure_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			leisureJob.m_HouseholdMemberType = InternalCompilerInterface.GetComponentTypeHandle<HouseholdMember>(ref this.__TypeHandle.__Game_Citizens_HouseholdMember_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			leisureJob.m_UpdateFrameType = InternalCompilerInterface.GetSharedComponentTypeHandle<UpdateFrame>(ref this.__TypeHandle.__Game_Simulation_UpdateFrame_SharedComponentTypeHandle, ref base.CheckedStateRef);
			leisureJob.m_TripType = InternalCompilerInterface.GetBufferTypeHandle<TripNeeded>(ref this.__TypeHandle.__Game_Citizens_TripNeeded_RW_BufferTypeHandle, ref base.CheckedStateRef);
			leisureJob.m_CreatureDataType = InternalCompilerInterface.GetComponentTypeHandle<CreatureData>(ref this.__TypeHandle.__Game_Prefabs_CreatureData_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			leisureJob.m_ResidentDataType = InternalCompilerInterface.GetComponentTypeHandle<ResidentData>(ref this.__TypeHandle.__Game_Prefabs_ResidentData_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			leisureJob.m_AreaVisitorType = InternalCompilerInterface.GetComponentTypeHandle<AreaVisitor>(ref this.__TypeHandle.__Game_Citizens_AreaVisitor_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			leisureJob.m_EngagedInActivityType = InternalCompilerInterface.GetComponentTypeHandle<EngagedInActivity>(ref this.__TypeHandle.__Game_Citizens_EngagedInActivity_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			leisureJob.m_PathInfos = InternalCompilerInterface.GetComponentLookup<PathInformation>(ref this.__TypeHandle.__Game_Pathfind_PathInformation_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_CurrentBuildings = InternalCompilerInterface.GetComponentLookup<CurrentBuilding>(ref this.__TypeHandle.__Game_Citizens_CurrentBuilding_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_BuildingData = InternalCompilerInterface.GetComponentLookup<Building>(ref this.__TypeHandle.__Game_Buildings_Building_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_PropertyRenters = InternalCompilerInterface.GetComponentLookup<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_CarKeepers = InternalCompilerInterface.GetComponentLookup<CarKeeper>(ref this.__TypeHandle.__Game_Citizens_CarKeeper_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_BicycleOwners = InternalCompilerInterface.GetComponentLookup<BicycleOwner>(ref this.__TypeHandle.__Game_Citizens_BicycleOwner_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_ParkedCarData = InternalCompilerInterface.GetComponentLookup<ParkedCar>(ref this.__TypeHandle.__Game_Vehicles_ParkedCar_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_PersonalCarData = InternalCompilerInterface.GetComponentLookup<Game.Vehicles.PersonalCar>(ref this.__TypeHandle.__Game_Vehicles_PersonalCar_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_Targets = InternalCompilerInterface.GetComponentLookup<Target>(ref this.__TypeHandle.__Game_Common_Target_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_PrefabRefs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_LeisureProviderDatas = InternalCompilerInterface.GetComponentLookup<LeisureProviderData>(ref this.__TypeHandle.__Game_Prefabs_LeisureProviderData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_LeisurePoints = LeisurePointsContext.Create(this, in singleton);
			leisureJob.m_Efficiencies = InternalCompilerInterface.GetBufferLookup<Efficiency>(ref this.__TypeHandle.__Game_Buildings_Efficiency_RO_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_Owners = InternalCompilerInterface.GetComponentLookup<Owner>(ref this.__TypeHandle.__Game_Common_Owner_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_Students = InternalCompilerInterface.GetComponentLookup<Game.Citizens.Student>(ref this.__TypeHandle.__Game_Citizens_Student_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_Workers = InternalCompilerInterface.GetComponentLookup<Worker>(ref this.__TypeHandle.__Game_Citizens_Worker_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_Households = InternalCompilerInterface.GetComponentLookup<Household>(ref this.__TypeHandle.__Game_Citizens_Household_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_Resources = InternalCompilerInterface.GetBufferLookup<Game.Economy.Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RO_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_CitizenDatas = InternalCompilerInterface.GetComponentLookup<Citizen>(ref this.__TypeHandle.__Game_Citizens_Citizen_RW_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_Renters = InternalCompilerInterface.GetComponentLookup<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_PrefabCarData = InternalCompilerInterface.GetComponentLookup<CarData>(ref this.__TypeHandle.__Game_Prefabs_CarData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_ObjectGeometryData = InternalCompilerInterface.GetComponentLookup<ObjectGeometryData>(ref this.__TypeHandle.__Game_Prefabs_ObjectGeometryData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_PrefabHumanData = InternalCompilerInterface.GetComponentLookup<HumanData>(ref this.__TypeHandle.__Game_Prefabs_HumanData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_Purposes = InternalCompilerInterface.GetComponentLookup<TravelPurpose>(ref this.__TypeHandle.__Game_Citizens_TravelPurpose_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_OutsideConnectionDatas = InternalCompilerInterface.GetComponentLookup<OutsideConnectionData>(ref this.__TypeHandle.__Game_Prefabs_OutsideConnectionData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_TouristHouseholds = InternalCompilerInterface.GetComponentLookup<TouristHousehold>(ref this.__TypeHandle.__Game_Citizens_TouristHousehold_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_IndustrialProcesses = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_ServiceAvailables = InternalCompilerInterface.GetComponentLookup<ServiceAvailable>(ref this.__TypeHandle.__Game_Companies_ServiceAvailable_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_PopulationData = InternalCompilerInterface.GetComponentLookup<Population>(ref this.__TypeHandle.__Game_City_Population_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_HouseholdCitizens = InternalCompilerInterface.GetBufferLookup<HouseholdCitizen>(ref this.__TypeHandle.__Game_Citizens_HouseholdCitizen_RO_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_CurrentDistrictData = InternalCompilerInterface.GetComponentLookup<CurrentDistrict>(ref this.__TypeHandle.__Game_Areas_CurrentDistrict_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_DistrictModifiers = InternalCompilerInterface.GetBufferLookup<DistrictModifier>(ref this.__TypeHandle.__Game_Areas_DistrictModifier_RO_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_EconomyParameters = this.m_EconomyParameterQuery.GetSingleton<EconomyParameterData>();
			leisureJob.m_ServiceUseContext = new LeisureServiceUseContext
			{
				m_WorkProviders = InternalCompilerInterface.GetComponentLookup<WorkProvider>(ref this.__TypeHandle.__Game_Companies_WorkProvider_RO_ComponentLookup, ref base.CheckedStateRef),
				m_WorkplaceDatas = InternalCompilerInterface.GetComponentLookup<WorkplaceData>(ref this.__TypeHandle.__Game_Prefabs_WorkplaceData_RO_ComponentLookup, ref base.CheckedStateRef),
				m_ProcessDatas = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup, ref base.CheckedStateRef),
				m_SpawnableBuildingDatas = InternalCompilerInterface.GetComponentLookup<SpawnableBuildingData>(ref this.__TypeHandle.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup, ref base.CheckedStateRef),
				m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef),
				m_ResourcePrefabs = this.m_ResourceSystem.GetPrefabs(),
				m_EconomyParameters = this.m_EconomyParameterQuery.GetSingleton<EconomyParameterData>()
			};
			leisureJob.m_TripPriorityParameters = this.m_TripPriorityParametersQuery.GetSingleton<TripPriorityParametersData>();
			leisureJob.m_LeisureConfig = singleton;
			leisureJob.m_LeisureDistrictConfig = leisureDistrictConfigData;
			leisureJob.m_CapacityHardCapMultiplier = this.__query_1191949483_2.GetSingleton<LeisurePathfindParametersData>().m_CapacityHardCapMultiplier;
			leisureJob.m_LeisureStates = InternalCompilerInterface.GetComponentLookup<LeisureState>(ref this.__TypeHandle.__Game_Citizens_LeisureState_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_Deleteds = InternalCompilerInterface.GetComponentLookup<Deleted>(ref this.__TypeHandle.__Game_Common_Deleted_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_LocationVisitors = InternalCompilerInterface.GetBufferLookup<LocationVisitor>(ref this.__TypeHandle.__Game_Buildings_LocationVisitor_RO_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_VisitLocationDatas = InternalCompilerInterface.GetComponentLookup<VisitLocationData>(ref this.__TypeHandle.__Game_Prefabs_VisitLocationData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_VisitLocationPerCellDatas = InternalCompilerInterface.GetComponentLookup<VisitLocationPerCellData>(ref this.__TypeHandle.__Game_Prefabs_VisitLocationPerCellData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_BuildingPrefabDatas = InternalCompilerInterface.GetComponentLookup<BuildingData>(ref this.__TypeHandle.__Game_Prefabs_BuildingData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_BuildingPropertyDatas = InternalCompilerInterface.GetComponentLookup<BuildingPropertyData>(ref this.__TypeHandle.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_InstalledUpgrades = InternalCompilerInterface.GetBufferLookup<InstalledUpgrade>(ref this.__TypeHandle.__Game_Buildings_InstalledUpgrade_RO_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_RideVisitors = InternalCompilerInterface.GetBufferLookup<RideVisitors>(ref this.__TypeHandle.__Game_Buildings_RideVisitors_RO_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_AmusementRideDatas = InternalCompilerInterface.GetComponentLookup<AmusementRideData>(ref this.__TypeHandle.__Game_Prefabs_AmusementRideData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_RideBuildings = InternalCompilerInterface.GetComponentLookup<Game.Buildings.AmusementRideBuilding>(ref this.__TypeHandle.__Game_Buildings_AmusementRideBuilding_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_VisitedLeisures = InternalCompilerInterface.GetBufferLookup<VisitedLeisures>(ref this.__TypeHandle.__Game_Citizens_VisitedLeisures_RW_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_LeisureSearchInfos = InternalCompilerInterface.GetComponentLookup<LeisureSearchInfo>(ref this.__TypeHandle.__Game_Citizens_LeisureSearchInfo_RW_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_LeisureSearchResults = InternalCompilerInterface.GetComponentLookup<LeisureSearchResult>(ref this.__TypeHandle.__Game_Citizens_LeisureSearchResult_RW_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_LeisureCandidates = InternalCompilerInterface.GetBufferLookup<LeisureCandidate>(ref this.__TypeHandle.__Game_Citizens_LeisureCandidate_RW_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_LeisureStayRolls = InternalCompilerInterface.GetBufferLookup<LeisureStayRoll>(ref this.__TypeHandle.__Game_Citizens_LeisureStayRoll_RW_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_CurrentOverlayDistricts = InternalCompilerInterface.GetComponentLookup<CurrentOverlayDistrict>(ref this.__TypeHandle.__Game_Areas_CurrentOverlayDistrict_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_LeisureDistricts = InternalCompilerInterface.GetComponentLookup<LeisureDistrict>(ref this.__TypeHandle.__Game_Areas_LeisureDistrict_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_DistrictProviders = InternalCompilerInterface.GetBufferLookup<LeisureDistrictProvider>(ref this.__TypeHandle.__Game_Areas_LeisureDistrictProvider_RO_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_Policies = InternalCompilerInterface.GetBufferLookup<Policy>(ref this.__TypeHandle.__Game_Policies_Policy_RO_BufferLookup, ref base.CheckedStateRef);
			leisureJob.m_ParkTierDatas = InternalCompilerInterface.GetComponentLookup<ParkTierData>(ref this.__TypeHandle.__Game_Prefabs_ParkTierData_RO_ComponentLookup, ref base.CheckedStateRef);
			leisureJob.m_LeisureAreaVisitorArchetype = this.m_LeisureAreaVisitorArchetype;
			leisureJob.m_SimulationFrame = this.m_SimulationSystem.frameIndex;
			leisureJob.m_TimeOfDay = this.m_TimeSystem.normalizedTime;
			leisureJob.m_UpdateFrameIndex = updateFrameWithInterval;
			leisureJob.m_Weather = value;
			leisureJob.m_Temperature = this.m_ClimateSystem.temperature;
			leisureJob.m_RandomSeed = RandomSeed.Next();
			leisureJob.m_PathfindTypes = this.m_PathfindTypes;
			JobHandle jobHandle2;
			leisureJob.m_HumanChunks = this.m_ResidentPrefabQuery.ToArchetypeChunkListAsync(base.World.UpdateAllocator.ToAllocator, out jobHandle2);
			leisureJob.m_PersonalCarSelectData = this.m_PersonalCarSelectData;
			leisureJob.m_PathfindQueue = this.m_PathFindSetupSystem.GetQueue(this, 64, 0).AsParallelWriter();
			leisureJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter();
			JobHandle jobHandle3;
			leisureJob.m_MeetingQueue = this.m_AddMeetingSystem.GetMeetingQueue(out jobHandle3).AsParallelWriter();
			leisureJob.m_LeisureQueue = this.m_LeisureQueue.AsParallelWriter();
			JobHandle jobHandle4;
			leisureJob.m_AreaVisitorEventQueue = this.m_AreaVisitorEventSystem.GetEventWriter(out jobHandle4);
			JobHandle jobHandle5;
			leisureJob.m_LeisureInflowQueue = this.m_LeisureContributionSystem.GetInflowWriter(out jobHandle5);
			leisureJob.m_RequestedLeisureTypes = this.m_RequestedLeisureTypes;
			leisureJob.m_ResultLeisureTypes = this.m_ResultLeisureTypes;
			leisureJob.m_SearchOutcomes = this.m_SearchOutcomes;
			leisureJob.m_SearchTargetAvailability = this.m_SearchTargetAvailability;
			leisureJob.m_OutsideSearchTargetAvailability = this.m_OutsideSearchTargetAvailability;
			leisureJob.m_TimeData = this.m_TimeDataQuery.GetSingleton<TimeData>();
			leisureJob.m_PopulationEntity = this.m_PopulationQuery.GetSingletonEntity();
			leisureJob.m_SmallCityLeisure = SmallCity<SCLeisure>.Create(ref base.CheckedStateRef, leisureJob.m_CommandBuffer);
			leisureJob.m_SmallCityJobs = SmallCity<SCJob>.Create();
            JobHandle jobHandle6 = leisureJob.ScheduleParallelByRef(this.m_LeisureQuery, JobUtils.CombineDependencies(base.Dependency, jobHandle2, jobHandle3, jobHandle, jobHandle4, jobHandle5));
            SmallCity<SCLeisure>.AddProducer(ref base.CheckedStateRef, jobHandle6);
			this.m_EndFrameBarrier.AddJobHandleForProducer(jobHandle6);
			this.m_ResourceSystem.AddPrefabsReader(jobHandle6);
			this.m_PathFindSetupSystem.AddQueueWriter(jobHandle6);
			this.m_PersonalCarSelectData.PostUpdate(jobHandle6);
			this.m_AreaVisitorEventSystem.AddJobHandleForProducer(jobHandle6);
			this.m_LeisureContributionSystem.AddInflowWriter(jobHandle6);
			this.m_WriteDeps = JobHandle.CombineDependencies(jobHandle6, this.m_WriteDeps);
			LeisureSystem.SpendLeisureJob spendLeisureJob = default(LeisureSystem.SpendLeisureJob);
			spendLeisureJob.m_ServiceAvailables = InternalCompilerInterface.GetComponentLookup<ServiceAvailable>(ref this.__TypeHandle.__Game_Companies_ServiceAvailable_RW_ComponentLookup, ref base.CheckedStateRef);
			spendLeisureJob.m_Resources = InternalCompilerInterface.GetBufferLookup<Game.Economy.Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferLookup, ref base.CheckedStateRef);
			spendLeisureJob.m_HouseholdMembers = InternalCompilerInterface.GetComponentLookup<HouseholdMember>(ref this.__TypeHandle.__Game_Citizens_HouseholdMember_RO_ComponentLookup, ref base.CheckedStateRef);
			spendLeisureJob.m_IndustrialProcesses = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup, ref base.CheckedStateRef);
			spendLeisureJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			spendLeisureJob.m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef);
			spendLeisureJob.m_ServiceCompanyDatas = InternalCompilerInterface.GetComponentLookup<ServiceCompanyData>(ref this.__TypeHandle.__Game_Companies_ServiceCompanyData_RO_ComponentLookup, ref base.CheckedStateRef);
			spendLeisureJob.m_ResourcePrefabs = this.m_ResourceSystem.GetPrefabs();
			spendLeisureJob.m_CompanyFinance = SmallCity<SCCompanyFinance>.Create(ref base.CheckedStateRef);
			JobHandle jobHandle7;
			spendLeisureJob.m_CitizensConsumptionAccumulator = this.m_CityProductionStatisticSystem.GetCityResourceUsageAccumulator(CityProductionStatisticSystem.CityResourceUsage.Consumer.Citizens, out jobHandle7);
			spendLeisureJob.m_LeisureQueue = this.m_LeisureQueue;
			JobHandle jobHandle8 = spendLeisureJob.Schedule(JobHandle.CombineDependencies(jobHandle6, jobHandle7));
			this.m_ResourceSystem.AddPrefabsReader(jobHandle8);
			this.m_CityProductionStatisticSystem.AddCityUsageAccumulatorWriter(CityProductionStatisticSystem.CityResourceUsage.Consumer.Citizens, jobHandle8);
			base.Dependency = jobHandle8;
		}
		public static void AddToTempList(NativeList<LeisureProviderData> tempProviderList, LeisureProviderData providerToAdd)
		{
			for (int i = 0; i < tempProviderList.Length; i++)
			{
				LeisureProviderData leisureProviderData = tempProviderList[i];
				if (leisureProviderData.m_LeisureType == providerToAdd.m_LeisureType && leisureProviderData.m_Resources == providerToAdd.m_Resources)
				{
					leisureProviderData.m_Efficiency += providerToAdd.m_Efficiency;
					tempProviderList[i] = leisureProviderData;
					return;
				}
			}
			tempProviderList.Add(in providerToAdd);
		}
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			this.__query_1191949483_0 = entityQueryBuilder.WithAll<LeisureConfigData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			this.__query_1191949483_1 = entityQueryBuilder.WithAll<LeisureDistrictConfigData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			this.__query_1191949483_2 = entityQueryBuilder.WithAll<LeisurePathfindParametersData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			entityQueryBuilder.Dispose();
		}
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}
		[Preserve]
		public LeisureSystem()
		{
		}
		public static readonly int kUpdatePerDay = 4096;
		public static readonly float kUpdateInterval = 5f;
		public static readonly float kCitizenUpdateSeconds = (float)(262144 / LeisureSystem.kUpdatePerDay * 16) / 60f;
		private SimulationSystem m_SimulationSystem;
		private EndFrameBarrier m_EndFrameBarrier;
		private PathfindSetupSystem m_PathFindSetupSystem;
		private TimeSystem m_TimeSystem;
		private ResourceSystem m_ResourceSystem;
		private ClimateSystem m_ClimateSystem;
		private AddMeetingSystem m_AddMeetingSystem;
		private CityProductionStatisticSystem m_CityProductionStatisticSystem;
		private CityConfigurationSystem m_CityConfigurationSystem;
		private AreaVisitorEventSystem m_AreaVisitorEventSystem;
		private LeisureContributionSystem m_LeisureContributionSystem;
		private EntityQuery m_LeisureQuery;
		private EntityQuery m_EconomyParameterQuery;
		private EntityQuery m_LeisureParameterQuery;
		private EntityQuery m_TripPriorityParametersQuery;
		private EntityQuery m_ResidentPrefabQuery;
		private EntityQuery m_TimeDataQuery;
		private EntityQuery m_PopulationQuery;
		private EntityQuery m_CarPrefabQuery;
		private ComponentTypeSet m_PathfindTypes;
		private NativeQueue<LeisureEvent> m_LeisureQueue;
		private PersonalCarSelectData m_PersonalCarSelectData;
		private EntityArchetype m_LeisureAreaVisitorArchetype;
		[EnumArray(typeof(LeisureType))]
		[DebugWatchValue]
		private NativeArray<int> m_RequestedLeisureTypes;
		[EnumArray(typeof(LeisureType))]
		[DebugWatchValue]
		private NativeArray<int> m_ResultLeisureTypes;
		[EnumArray(typeof(LeisureSystem.LeisureSearchOutcome))]
		[DebugWatchValue]
		private NativeArray<int> m_SearchOutcomes;
		[EnumArray(typeof(PathTargetAvailability))]
		[DebugWatchValue]
		private NativeArray<int> m_SearchTargetAvailability;
		[EnumArray(typeof(PathTargetAvailability))]
		[DebugWatchValue]
		private NativeArray<int> m_OutsideSearchTargetAvailability;
		[DebugWatchDeps]
		private JobHandle m_WriteDeps;
		private LeisureSystem.TypeHandle __TypeHandle;
		private EntityQuery __query_1191949483_0;
		private EntityQuery __query_1191949483_1;
		private EntityQuery __query_1191949483_2;
		public enum LeisureSearchOutcome
		{
			Committed,
			NoDestinationInDistrict,
			NoDestinationOutside,
			InvalidDestination,
			RoundTripTooLong,
			StayTooLong,
			Count
		}
		[BurstCompile]
		private struct SpendLeisureJob : IJob
		{
			public SmallCity<SCCompanyFinance> m_CompanyFinance;
			public void Execute()
			{
				LeisureEvent leisureEvent;
				while (this.m_LeisureQueue.TryDequeue(out leisureEvent))
				{
					if (this.m_HouseholdMembers.HasComponent(leisureEvent.m_Citizen) && this.m_Prefabs.HasComponent(leisureEvent.m_Provider))
					{
						Entity household = this.m_HouseholdMembers[leisureEvent.m_Citizen].m_Household;
						Entity prefab = this.m_Prefabs[leisureEvent.m_Provider].m_Prefab;
						if (this.m_IndustrialProcesses.HasComponent(prefab))
						{
							Resource resource = this.m_IndustrialProcesses[prefab].m_Output.m_Resource;
							if (resource != Resource.NoResource && this.m_Resources.HasBuffer(leisureEvent.m_Provider) && this.m_Resources.HasBuffer(household))
							{
								bool flag = false;
								float marketPrice = EconomyUtils.GetMarketPrice(resource, this.m_ResourcePrefabs, ref this.m_ResourceDatas);
								int num = 0;
								float num2 = 1f;
								if (this.m_ServiceAvailables.HasComponent(leisureEvent.m_Provider) && this.m_ServiceCompanyDatas.HasComponent(prefab))
								{
									ServiceAvailable serviceAvailable = this.m_ServiceAvailables[leisureEvent.m_Provider];
									ServiceCompanyData serviceCompanyData = this.m_ServiceCompanyDatas[prefab];
									if (serviceAvailable.m_ServiceAvailable > 0)
									{
										num = leisureEvent.m_ServiceUse;
										serviceAvailable.m_ServiceAvailable -= num;
										serviceAvailable.m_MeanPriority = math.lerp(serviceAvailable.m_MeanPriority, (float)serviceAvailable.m_ServiceAvailable / (float)serviceCompanyData.m_MaxService, 0.1f);
										this.m_ServiceAvailables[leisureEvent.m_Provider] = serviceAvailable;
										num2 = EconomyUtils.GetServicePriceMultiplier((float)serviceAvailable.m_ServiceAvailable, serviceCompanyData.m_MaxService);
									}
									else
									{
										flag = true;
									}
								}
								if (!flag)
								{
									DynamicBuffer<Game.Economy.Resources> dynamicBuffer = this.m_Resources[leisureEvent.m_Provider];
									num = math.min(EconomyUtils.GetResources(resource, dynamicBuffer), num);
									int num3 = (int)((float)num * marketPrice * num2);
									DynamicBuffer<Game.Economy.Resources> dynamicBuffer2 = this.m_Resources[household];
									EconomyUtils.AddResources(resource, -num, dynamicBuffer);
									m_CompanyFinance.Get().AddMoney(leisureEvent.m_Provider, num3, FinanceType.LeisureIncome, dynamicBuffer);
									EconomyUtils.AddResources(Resource.Money, -Mathf.RoundToInt((float)num3), dynamicBuffer2);
									ref NativeArray<int> ptr = ref this.m_CitizensConsumptionAccumulator;
									int resourceIndex = EconomyUtils.GetResourceIndex(resource);
									ptr[resourceIndex] += num;
								}
							}
						}
					}
				}
			}
			public NativeQueue<LeisureEvent> m_LeisureQueue;
			public ComponentLookup<ServiceAvailable> m_ServiceAvailables;
			public BufferLookup<Game.Economy.Resources> m_Resources;
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_Prefabs;
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> m_IndustrialProcesses;
			[ReadOnly]
			public ComponentLookup<HouseholdMember> m_HouseholdMembers;
			[ReadOnly]
			public ComponentLookup<ResourceData> m_ResourceDatas;
			[ReadOnly]
			public ComponentLookup<ServiceCompanyData> m_ServiceCompanyDatas;
			[ReadOnly]
			public ResourcePrefabs m_ResourcePrefabs;
			public NativeArray<int> m_CitizensConsumptionAccumulator;
		}
		[BurstCompile]
		private struct LeisureJob : IJobChunk
		{
			public SmallCity<SCLeisure> m_SmallCityLeisure;
			public SmallCity<SCJob> m_SmallCityJobs;
			public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				if (chunk.GetSharedComponent<UpdateFrame>(this.m_UpdateFrameType).m_Index != this.m_UpdateFrameIndex)
				{
					return;
				}
				m_SmallCityLeisure.SetCommandBuffer(m_CommandBuffer, unfilteredChunkIndex);
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				NativeArray<Leisure> nativeArray2 = chunk.GetNativeArray<Leisure>(ref this.m_LeisureType);
				NativeArray<HouseholdMember> nativeArray3 = chunk.GetNativeArray<HouseholdMember>(ref this.m_HouseholdMemberType);
				BufferAccessor<TripNeeded> bufferAccessor = chunk.GetBufferAccessor<TripNeeded>(ref this.m_TripType);
				NativeArray<AreaVisitor> nativeArray4 = chunk.GetNativeArray<AreaVisitor>(ref this.m_AreaVisitorType);
				int population = this.m_PopulationData[this.m_PopulationEntity].m_Population;
				bool flag = chunk.Has<EngagedInActivity>(ref this.m_EngagedInActivityType);
				Unity.Mathematics.Random random = this.m_RandomSeed.GetRandom(unfilteredChunkIndex);
				for (int i = 0; i < nativeArray.Length; i++)
				{
					Entity entity = nativeArray[i];
					Leisure leisure = nativeArray2[i];
					DynamicBuffer<TripNeeded> dynamicBuffer = bufferAccessor[i];
					AreaVisitor areaVisitor = nativeArray4[i];
					Citizen citizen = this.m_CitizenDatas[entity];
					bool flag2 = this.m_Purposes.HasComponent(entity) && this.m_Purposes[entity].m_Purpose == Game.Citizens.Purpose.Traveling;
					bool flag3 = chunk.IsComponentEnabled<AreaVisitor>(ref this.m_AreaVisitorType, i) && !this.TryResolveLeisureDistrictOf(unfilteredChunkIndex, entity, areaVisitor.m_VisitorEntity);
					bool flag4 = chunk.IsComponentEnabled<AreaVisitor>(ref this.m_AreaVisitorType, i) && this.m_LeisureStates.HasComponent(areaVisitor.m_VisitorEntity);
					Entity entity2 = leisure.m_TargetAgent;
					Entity entity3 = Entity.Null;
					LeisureProviderData leisureProviderData = default(LeisureProviderData);
					if (leisure.m_TargetAgent != Entity.Null && this.m_CurrentBuildings.HasComponent(entity))
					{
						Entity currentBuilding = this.m_CurrentBuildings[entity].m_CurrentBuilding;
						if (this.m_PropertyRenters.HasComponent(leisure.m_TargetAgent) && this.m_PropertyRenters[leisure.m_TargetAgent].m_Property == currentBuilding && this.m_PrefabRefs.HasComponent(leisure.m_TargetAgent))
						{
							Entity prefab = this.m_PrefabRefs[leisure.m_TargetAgent].m_Prefab;
							if (this.m_LeisureProviderDatas.HasComponent(prefab))
							{
								entity3 = prefab;
								leisureProviderData = this.m_LeisureProviderDatas[entity3];
							}
						}
						else if (this.m_PrefabRefs.HasComponent(currentBuilding))
						{
							Entity prefab2 = this.m_PrefabRefs[currentBuilding].m_Prefab;
							entity2 = currentBuilding;
							if (this.m_LeisureProviderDatas.HasComponent(prefab2))
							{
								entity3 = prefab2;
								leisureProviderData = this.m_LeisureProviderDatas[entity3];
							}
							else if (flag2 && this.m_OutsideConnectionDatas.HasComponent(prefab2))
							{
								entity3 = prefab2;
								leisureProviderData = new LeisureProviderData
								{
									m_Efficiency = 20,
									m_LeisureType = LeisureType.Travel,
									m_Resources = Resource.NoResource
								};
							}
						}
					}
					if (entity3 != Entity.Null)
					{
						bool flag5 = !flag4 && !flag && leisureProviderData.m_LeisureType != LeisureType.Travel;
						LeisureState leisureState;
						if (this.SpendLeisure(unfilteredChunkIndex, entity, areaVisitor.m_VisitorEntity, ref citizen, ref leisure, entity2, flag, flag5, ref random) && this.m_LeisureStates.TryGetComponent(areaVisitor.m_VisitorEntity, out leisureState))
						{
							if (flag3)
							{
								this.LeaveLeisureDistrict(unfilteredChunkIndex, entity, areaVisitor.m_VisitorEntity, entity2, AreaVisitorEventReason.InvalidDestination, true, leisure.m_LastPossibleFrame);
								this.m_CommandBuffer.RemoveComponent<CmpLeisureStart>(unfilteredChunkIndex, entity);
								this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity);
							}
							else if (leisureState.m_FirstUpdateAtTarget)
							{
								bool visitAmenities = leisureState.m_VisitAmenities;
								this.EnterLeisureDistrict(unfilteredChunkIndex, entity, leisure.m_TargetAgent, areaVisitor.m_VisitorEntity, leisure.m_LastPossibleFrame, visitAmenities, ref leisureState);
							}
							else if (!flag && leisureState.m_LeisureDistrict != Entity.Null && leisureState.m_LeisureChangeFrame <= this.m_SimulationFrame)
							{
								uint num = ((leisure.m_LastPossibleFrame > this.m_SimulationFrame) ? (leisure.m_LastPossibleFrame - this.m_SimulationFrame) : 0U);
								if (this.HasFinishedPlannedVisits(areaVisitor.m_VisitorEntity, in leisureState))
								{
									this.LeaveLeisureDistrict(unfilteredChunkIndex, entity, areaVisitor.m_VisitorEntity, entity2, AreaVisitorEventReason.VisitComplete, true, leisure.m_LastPossibleFrame);
									this.m_CommandBuffer.RemoveComponent<CmpLeisureStart>(unfilteredChunkIndex, entity);
									this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity);
								}
								else if (num >= (uint)this.m_LeisureConfig.m_MinVisitDuration)
								{
									this.RetargetLeisureDistrict(unfilteredChunkIndex, entity, areaVisitor.m_VisitorEntity, ref leisure);
								}
								else
								{
									leisureState.m_LeisureChangeFrame = uint.MaxValue;
									this.m_CommandBuffer.SetComponent<LeisureState>(unfilteredChunkIndex, areaVisitor.m_VisitorEntity, leisureState);
								}
							}
						}
						nativeArray2[i] = leisure;
						this.m_CitizenDatas[entity] = citizen;
					}
					else if (!flag2 && this.m_PathInfos.HasComponent(entity))
					{
						PathInformation pathInformation = this.m_PathInfos[entity];
						if ((pathInformation.m_State & PathFlags.Pending) == (PathFlags)0)
						{
							Entity destination = pathInformation.m_Destination;
							if ((this.m_PropertyRenters.HasComponent(destination) || this.m_PrefabRefs.HasComponent(destination)) && !this.m_Targets.HasComponent(entity))
							{
								bool flag6 = !this.m_Workers.HasComponent(entity) || m_SmallCityJobs.Get().IsTodayOffDay(citizen, ref this.m_EconomyParameters, this.m_SimulationFrame, this.m_TimeData, population) || !WorkerSystem.IsTimeToWork(citizen, this.m_Workers[entity], ref this.m_EconomyParameters, this.m_TimeOfDay);
								bool flag7 = !this.m_Students.HasComponent(entity) || !Game.Simulation.StudentSystem.IsTimeToStudy(citizen, this.m_Students[entity], ref this.m_EconomyParameters, this.m_TimeOfDay, this.m_SimulationFrame, this.m_TimeData, population);
								CurrentOverlayDistrict overlayDistrict = AreaUtils.GetOverlayDistrict(destination, ref this.m_CurrentOverlayDistricts, ref this.m_PropertyRenters);
								LeisureDistrict leisureDistrict;
								bool flag8 = overlayDistrict.m_District != Entity.Null && this.m_LeisureDistricts.TryGetComponent(overlayDistrict.m_District, out leisureDistrict);
								bool flag9 = (flag6 && flag7) || (flag8 && flag4);
								LeisureState leisureState2;
								bool flag10 = chunk.IsComponentEnabled<AreaVisitor>(ref this.m_AreaVisitorType, i) && this.m_LeisureStates.TryGetComponent(areaVisitor.m_VisitorEntity, out leisureState2) && leisureState2.m_LeisureDistrict != Entity.Null;
								uint num2 = (flag8 ? leisure.m_LastPossibleFrameSkippingWork : leisure.m_LastPossibleFrame);
								float num3 = ((num2 > this.m_SimulationFrame) ? ((num2 - this.m_SimulationFrame) / 60f) : 0f);
								float num4 = (flag8 ? this.m_LeisureConfig.m_VisitDuration : this.GetRequiredStaySeconds(destination, citizen.GetLeisureCounter()));
								float num5 = num3 * this.m_LeisureConfig.m_RoundTripTimeTolerance;
								float num6 = 2f * pathInformation.m_Duration;
								bool flag11 = flag10 || num5 >= num6 + num4;
								bool flag12 = !flag11 && num5 >= num6 + this.m_LeisureConfig.m_VisitDuration;
								if (this.m_LeisureSearchResults.HasComponent(entity))
								{
									Entity entity4 = entity;
									LeisureSearchResult leisureSearchResult = new LeisureSearchResult
									{
										m_ResultFrame = this.m_SimulationFrame,
										m_Outcome = (flag11 ? Game.Simulation.LeisureSystem.LeisureSearchOutcome.Committed : (flag12 ? Game.Simulation.LeisureSystem.LeisureSearchOutcome.StayTooLong : Game.Simulation.LeisureSystem.LeisureSearchOutcome.RoundTripTooLong)),
										m_TargetAvailability = pathInformation.m_TargetAvailability,
										m_Destination = destination,
										m_Methods = pathInformation.m_Methods,
										m_FreeForLeisure = flag9,
										m_PartOfLeisureDistrict = flag8,
										m_InsideLeisureDistrict = flag10,
										m_TravelSeconds = pathInformation.m_Duration,
										m_Distance = pathInformation.m_Distance,
										m_TotalCost = pathInformation.m_TotalCost,
										m_LeisureSecondsLeft = num3,
										m_ToleratedSeconds = num5,
										m_RequiredStaySeconds = num4
									};
									this.m_LeisureSearchResults[entity4] = leisureSearchResult;
								}
								if (flag9 && flag11 && this.m_LeisureProviderDatas.TryGetComponent(this.m_PrefabRefs[destination].m_Prefab, out leisureProviderData))
								{
									if (leisureProviderData.m_LeisureType < LeisureType.Count)
									{
										DebugWatchCounters.Increment(this.m_ResultLeisureTypes, (int)leisureProviderData.m_LeisureType);
									}
									leisure.m_TargetAgent = destination;
									if (flag8)
									{
										leisure.m_LastPossibleFrame = leisure.m_LastPossibleFrameSkippingWork;
										if (flag4)
										{
											this.ResetVisitorTargetState(unfilteredChunkIndex, areaVisitor.m_VisitorEntity, pathInformation.m_Distance);
										}
										else
										{
											this.InitLeisureDistrictVisitor(unfilteredChunkIndex, entity, destination, overlayDistrict, LeisureUtils.GetTravelMethod(pathInformation.m_Methods), ref areaVisitor);
										}
									}
									nativeArray2[i] = leisure;
									m_SmallCityLeisure.Get().SetLeisureStart(entity, destination);
									dynamicBuffer.Add(new TripNeeded
									{
										m_TargetAgent = destination,
										m_Purpose = Game.Citizens.Purpose.Leisure,
										m_Priority = 128
									});
									this.m_CommandBuffer.AddComponent<Target>(unfilteredChunkIndex, entity, new Target
									{
										m_Target = destination
									});
									DebugWatchCounters.Increment(this.m_SearchOutcomes, 0);
								}
								else
								{
									if (this.m_Purposes.HasComponent(entity) && (this.m_Purposes[entity].m_Purpose == Game.Citizens.Purpose.Leisure || this.m_Purposes[entity].m_Purpose == Game.Citizens.Purpose.Traveling))
									{
										this.m_CommandBuffer.RemoveComponent<TravelPurpose>(unfilteredChunkIndex, entity);
									}
									this.LeaveLeisureDistrict(unfilteredChunkIndex, entity, areaVisitor.m_VisitorEntity, leisure.m_TargetAgent, AreaVisitorEventReason.VisitRevert, chunk.IsComponentEnabled<AreaVisitor>(ref this.m_AreaVisitorType, i), leisure.m_LastPossibleFrame);
									this.m_CommandBuffer.RemoveComponent<CmpLeisureStart>(unfilteredChunkIndex, entity);
									this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity);
									this.m_CommandBuffer.RemoveComponent(unfilteredChunkIndex, entity, in this.m_PathfindTypes);
									if (flag9 && !flag11)
									{
										this.m_CommandBuffer.SetComponent<LeisureSeekerCooldown>(unfilteredChunkIndex, entity, new LeisureSeekerCooldown
										{
											m_EndFrame = this.m_SimulationFrame + CitizenBehaviorSystem.kLeisureSeekerCooldownFrames
										});
										this.ReportRoundTripTooLong(entity, destination);
										DebugWatchCounters.Increment(this.m_SearchOutcomes, flag12 ? 5 : 4);
									}
								}
							}
							else if (!this.m_Targets.HasComponent(entity))
							{
								if (this.m_Purposes.HasComponent(entity) && (this.m_Purposes[entity].m_Purpose == Game.Citizens.Purpose.Leisure || this.m_Purposes[entity].m_Purpose == Game.Citizens.Purpose.Traveling))
								{
									this.m_CommandBuffer.RemoveComponent<TravelPurpose>(unfilteredChunkIndex, entity);
								}
								LeisureState leisureState3 = default(LeisureState);
								bool flag13 = areaVisitor.m_VisitorEntity != Entity.Null && this.m_LeisureStates.TryGetComponent(areaVisitor.m_VisitorEntity, out leisureState3) && leisureState3.m_VisitAmenities;
								LeisureState leisureState4;
								bool flag14 = areaVisitor.m_VisitorEntity != Entity.Null && this.m_LeisureStates.TryGetComponent(areaVisitor.m_VisitorEntity, out leisureState4) && leisureState4.m_LeisureDistrict != Entity.Null;
								LeisureSystem.LeisureSearchOutcome leisureSearchOutcome = ((destination == Entity.Null) ? (flag14 ? LeisureSystem.LeisureSearchOutcome.NoDestinationInDistrict : LeisureSystem.LeisureSearchOutcome.NoDestinationOutside) : LeisureSystem.LeisureSearchOutcome.InvalidDestination);
								DebugWatchCounters.Increment(this.m_SearchOutcomes, (int)leisureSearchOutcome);
								if (this.m_LeisureSearchResults.HasComponent(entity))
								{
									Entity entity5 = entity;
									LeisureSearchResult leisureSearchResult = new LeisureSearchResult
									{
										m_ResultFrame = this.m_SimulationFrame,
										m_Outcome = (Game.Simulation.LeisureSystem.LeisureSearchOutcome)leisureSearchOutcome,
										m_TargetAvailability = pathInformation.m_TargetAvailability,
										m_Destination = destination,
										m_FreeForLeisure = true,
										m_InsideLeisureDistrict = flag14
									};
									this.m_LeisureSearchResults[entity5] = leisureSearchResult;
								}
								if (destination == Entity.Null)
								{
									DebugWatchCounters.Increment(flag14 ? this.m_SearchTargetAvailability : this.m_OutsideSearchTargetAvailability, (int)pathInformation.m_TargetAvailability);
								}
								bool flag15 = pathInformation.m_TargetAvailability == PathTargetAvailability.NoEndTargets;
								if (destination == Entity.Null && flag14 && pathInformation.m_TargetAvailability == PathTargetAvailability.NoStartTargets && this.m_SimulationFrame < leisure.m_LastPossibleFrame)
								{
									this.m_CommandBuffer.RemoveComponent(unfilteredChunkIndex, entity, in this.m_PathfindTypes);
								}
								else if (destination == Entity.Null && flag15 && flag13 && this.m_SimulationFrame < leisure.m_LastPossibleFrame)
								{
									leisureState3.m_VisitAmenities = false;
									leisureState3.m_AmenityNotFound = true;
									this.m_CommandBuffer.SetComponent<LeisureState>(unfilteredChunkIndex, areaVisitor.m_VisitorEntity, leisureState3);
									this.m_CommandBuffer.RemoveComponent(unfilteredChunkIndex, entity, in this.m_PathfindTypes);
								}
								else
								{
									LeisureType desired = m_SmallCityLeisure.Get().GetDesiredLeisureType(entity);
                                    if (m_SmallCityLeisure.Get().PrintLeisureIssue(entity, desired)) {
                                        m_SmallCityLeisure.Get().SetLeisureAttempts(entity);
                                    }
                                    AreaVisitorEventReason areaVisitorEventReason = ((destination == Entity.Null && flag15) ? this.GetNothingOfferedReason(areaVisitor.m_VisitorEntity, flag13) : AreaVisitorEventReason.InvalidDestination);
									this.LeaveLeisureDistrict(unfilteredChunkIndex, entity, areaVisitor.m_VisitorEntity, leisure.m_TargetAgent, areaVisitorEventReason, chunk.IsComponentEnabled<AreaVisitor>(ref this.m_AreaVisitorType, i), leisure.m_LastPossibleFrame);
									this.m_CommandBuffer.RemoveComponent<CmpLeisureStart>(unfilteredChunkIndex, entity);
									this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity);
									this.m_CommandBuffer.RemoveComponent(unfilteredChunkIndex, entity, in this.m_PathfindTypes);
									this.m_CommandBuffer.SetComponent<LeisureSeekerCooldown>(unfilteredChunkIndex, entity, new LeisureSeekerCooldown
									{
										m_EndFrame = this.m_SimulationFrame + CitizenBehaviorSystem.kLeisureSeekerCooldownFrames
									});
								}
							}
						}
					}
					else if (flag3)
					{
						this.LeaveLeisureDistrict(unfilteredChunkIndex, entity, areaVisitor.m_VisitorEntity, entity2, AreaVisitorEventReason.InvalidDestination, true, leisure.m_LastPossibleFrame);
						this.m_CommandBuffer.RemoveComponent<CmpLeisureStart>(unfilteredChunkIndex, entity);
						this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity);
					}
					else if (!this.m_Purposes.HasComponent(entity))
					{
                        if (!flag4 && leisure.m_TargetAgent != Entity.Null && m_SmallCityLeisure.Get().UsesNormalLeisure(entity)
                            && !m_SmallCityLeisure.Get().IsEndOfLeisure(entity)) {
                            continue;
                        }
						Entity household = nativeArray3[i].m_Household;
						Entity entity6 = (chunk.IsComponentEnabled<AreaVisitor>(ref this.m_AreaVisitorType, i) ? areaVisitor.m_VisitorEntity : Entity.Null);
						this.FindLeisure(unfilteredChunkIndex, entity, household, citizen, entity6, in leisure, ref random, this.m_TouristHouseholds.HasComponent(household));
						nativeArray2[i] = leisure;
					}
				}
			}
			private bool SpendLeisure(int index, Entity entity, Entity areaVisitorEntity, ref Citizen citizen, ref Leisure leisure, Entity providerEntity, bool isEngagedInActivity, bool isOrdinaryStay, ref Unity.Mathematics.Random random)
			{
				bool flag = this.m_BuildingData.HasComponent(providerEntity) && BuildingUtils.CheckOption(this.m_BuildingData[providerEntity], BuildingOption.Inactive);
				Game.Buildings.AmusementRideBuilding amusementRideBuilding;
				if (!flag && LeisureUtils.TryGetRide(providerEntity, ref this.m_PropertyRenters, ref this.m_RideBuildings, out amusementRideBuilding))
				{
					flag = (amusementRideBuilding.m_Flags & AmusementRideFlags.OutOfOrder) > AmusementRideFlags.None;
				}
				if (!flag)
				{
					flag = OverlayDistrictUtils.IsOutsideRequiredDistrict(providerEntity, ref this.m_Efficiencies, ref this.m_Owners, ref this.m_PropertyRenters);
				}
				Entity prefab = this.m_PrefabRefs[providerEntity].m_Prefab;
				ServiceAvailable serviceAvailable;
				if (this.m_ServiceAvailables.TryGetComponent(providerEntity, out serviceAvailable) && LeisureUtils.GetServiceAvailability(providerEntity, prefab, serviceAvailable.m_ServiceAvailable, ref this.m_IndustrialProcesses, ref this.m_Resources) <= 0f)
				{
					flag = true;
				}
				if (!flag)
				{
					LeisureEvent leisureEvent = new LeisureEvent
					{
						m_Citizen = entity,
						m_Provider = providerEntity
					};
                    if (this.m_ServiceAvailables.HasComponent(providerEntity)) {
                        if (m_SmallCityLeisure.Get().TryGetNormalServiceUse(entity, providerEntity, out int serviceUse)) {
                            leisureEvent.m_ServiceUse = serviceUse;
                        } else {
                            VisitLocationContext visitLocationContext = this.BuildVisitLocationContext();
                            float num;

                            if (LeisureUtils.TryGetServiceUsePerDay(providerEntity, prefab, in this.m_LeisureConfig, ref visitLocationContext, ref this.m_ServiceUseContext, out num)) {
                                leisureEvent.m_ServiceUse = MathUtils.RoundToIntRandom(ref random, num / LeisureSystem.GetCitizenUpdatesPerDay());
                            }
                        }
                    }
                    if (!m_SmallCityLeisure.Get().IsEndOfSpending(entity)) {
                        this.m_LeisureQueue.Enqueue(leisureEvent);
                    }
                    m_SmallCityLeisure.Get().ResetAttempts(entity);
				}
				AreaVisitorEventReason areaVisitorEventReason;
				// Keep vanilla district visits and rides intact; use mod timing for ordinary visits.
                bool useSCJ = isOrdinaryStay && m_SmallCityLeisure.Get().UsesNormalLeisure(entity);
                bool timeUp = useSCJ ? m_SmallCityLeisure.Get().IsEndOfLeisure(entity) : this.m_SimulationFrame >= leisure.m_LastPossibleFrame;
                if ((timeUp || flag) && !isEngagedInActivity)
				{
					areaVisitorEventReason = (flag ? AreaVisitorEventReason.ProviderFailed : AreaVisitorEventReason.LeisureTimeUp);
					Game.Buildings.AmusementRideBuilding amusementRideBuilding2;
					if (!flag && leisure.m_LastPossibleFrame == 0U && LeisureUtils.TryGetRide(providerEntity, ref this.m_PropertyRenters, ref this.m_RideBuildings, out amusementRideBuilding2))
					{
						this.GainLeisure(ref citizen, providerEntity, LeisureUtils.GetRideLeisureGain(in this.m_LeisureConfig), ref random);
					}
				}
				else
				{
					if (!isOrdinaryStay)
					{
						return true;
					}
					float num2 = LeisureUtils.GetLeisureGainPerRound(in this.m_LeisureConfig) * LeisureSystem.GetRoundsPerCitizenUpdate(in this.m_LeisureConfig);
					int num3 = MathUtils.RoundToIntRandom(ref random, num2);
					this.GainLeisure(ref citizen, providerEntity, num3, ref random);
                    if (useSCJ) {
                        return true;
                    }
					float num4 = -1f;
					if (citizen.GetLeisureCounter() >= 15)
					{
						areaVisitorEventReason = AreaVisitorEventReason.VisitComplete;
					}
					else
					{
						num4 = random.NextFloat();
						areaVisitorEventReason = ((num4 < this.GetLeaveChancePerCitizenUpdate(providerEntity, in citizen)) ? AreaVisitorEventReason.LostInterest : AreaVisitorEventReason.Default);
					}
					this.TraceStayRoll(entity, providerEntity, in citizen, num3, num4, areaVisitorEventReason);
					if (areaVisitorEventReason == AreaVisitorEventReason.Default)
					{
						return true;
					}
				}
				this.m_AreaVisitorEventQueue.Enqueue(new AreaVisitorEvent
				{
					m_Citizen = entity,
					m_Provider = providerEntity,
					m_Action = AreaVisitorActionType.Leave,
					m_Reason = areaVisitorEventReason,
					m_Source = AreaVisitorEventSource.Leisure,
					m_LastPossibleFrameAtLeave = leisure.m_LastPossibleFrame
				});
				this.m_CommandBuffer.RemoveComponent<CmpLeisureStart>(index, entity);
				this.m_CommandBuffer.RemoveComponent<Leisure>(index, entity);
				return false;
			}
			private void GainLeisure(ref Citizen citizen, Entity providerEntity, int gain, ref Unity.Mathematics.Random random)
			{
				int leisureCounter = citizen.GetLeisureCounter();
				gain = math.min(gain, 15 - leisureCounter);
				if (gain <= 0)
				{
					return;
				}
				float visitGrade = LeisureUtils.GetVisitGrade(in this.m_LeisureConfig, this.GetVenueValue(providerEntity));
				float blendedLeisureQuality = LeisureUtils.GetBlendedLeisureQuality(citizen.GetLeisureQuality(), leisureCounter, gain, visitGrade);
				citizen.SetLeisureQuality(MathUtils.RoundToIntRandom(ref random, blendedLeisureQuality));
				citizen.SetLeisureCounter(leisureCounter + gain);
				if ((citizen.m_State & (CitizenFlags.Tourist | CitizenFlags.Commuter)) == CitizenFlags.None)
				{
					this.m_LeisureInflowQueue.Enqueue(new LeisureInflow
					{
						m_Venue = providerEntity,
						m_Gain = (float)gain,
						m_Grade = visitGrade
					});
				}
			}
			private float GetVenueValue(Entity providerEntity)
			{
				float occupancyValue = LeisureUtils.GetOccupancyValue(in this.m_LeisureConfig, this.GetProviderOccupancy(providerEntity));
				return LeisureUtils.GetOccupancyAdjustedLeisurePoints(providerEntity, occupancyValue, ref this.m_LeisurePoints);
			}
			private float GetLeaveChancePerCitizenUpdate(Entity providerEntity, in Citizen citizen)
			{
				float venueValue = this.GetVenueValue(providerEntity);
				Citizen citizen2 = citizen;
				int leisureCounter = citizen2.GetLeisureCounter();
				citizen2 = citizen;
				return LeisureSystem.GetLeaveChancePerCitizenUpdate(LeisureUtils.GetLeaveChancePerRound(in this.m_LeisureConfig, venueValue, leisureCounter, citizen2.GetLeisureQuality()), in this.m_LeisureConfig);
			}
			private void TraceStayRoll(Entity entity, Entity providerEntity, in Citizen citizen, int gain, float roll, AreaVisitorEventReason outcome)
			{
				DynamicBuffer<LeisureStayRoll> dynamicBuffer;
				if (!this.m_LeisureStayRolls.TryGetBuffer(entity, out dynamicBuffer))
				{
					return;
				}
				if (dynamicBuffer.Length > 0 && dynamicBuffer[dynamicBuffer.Length - 1].m_Provider != providerEntity)
				{
					dynamicBuffer.Clear();
				}
				if (dynamicBuffer.Length >= 20)
				{
					dynamicBuffer.RemoveAt(0);
				}
				float venueValue = this.GetVenueValue(providerEntity);
				Citizen citizen2 = citizen;
				int leisureCounter = citizen2.GetLeisureCounter();
				citizen2 = citizen;
				int leisureQuality = citizen2.GetLeisureQuality();
				float leaveChancePerRound = LeisureUtils.GetLeaveChancePerRound(in this.m_LeisureConfig, venueValue, leisureCounter, leisureQuality);
				dynamicBuffer.Add(new LeisureStayRoll
				{
					m_Provider = providerEntity,
					m_Gain = gain,
					m_Counter = leisureCounter,
					m_Quality = leisureQuality,
					m_VisitGrade = LeisureUtils.GetVisitGrade(in this.m_LeisureConfig, venueValue),
					m_VenueValueRatio = LeisureUtils.GetVenueValueRatio(in this.m_LeisureConfig, venueValue),
					m_BaseChancePerRound = LeisureUtils.GetBaseLeaveChancePerRound(in this.m_LeisureConfig, venueValue),
					m_Shortfall = LeisureUtils.GetLeaveChanceShortfall(in this.m_LeisureConfig, venueValue, leisureQuality),
					m_ChancePerRound = leaveChancePerRound,
					m_RoundsPerUpdate = LeisureSystem.GetRoundsPerCitizenUpdate(in this.m_LeisureConfig),
					m_ChancePerRoll = LeisureSystem.GetLeaveChancePerCitizenUpdate(leaveChancePerRound, in this.m_LeisureConfig),
					m_Roll = roll,
					m_Outcome = outcome
				});
			}
			private float GetRequiredStaySeconds(Entity destination, int leisureCounter)
			{
				Game.Buildings.AmusementRideBuilding amusementRideBuilding;
				PrefabRef prefabRef;
				if (LeisureUtils.TryGetRide(destination, ref this.m_PropertyRenters, ref this.m_RideBuildings, out amusementRideBuilding) || !this.m_PrefabRefs.TryGetComponent(destination, out prefabRef) || !this.m_LeisureProviderDatas.HasComponent(prefabRef.m_Prefab))
				{
					return this.m_LeisureConfig.m_VisitDuration;
				}
				return LeisureUtils.GetRequiredStayRounds(in this.m_LeisureConfig, this.GetVenueValue(destination), leisureCounter) * this.m_LeisureConfig.m_VisitDuration;
			}
            private float GetWeight(Entity citizen, LeisureType type, int disposableIncome, int affluenceIncome, CitizenAge age) {
				float num = 1f;
				float num2;
				float num3;
				float num4;
				switch (type)
				{
				case LeisureType.Meals:
					num2 = 10f;
					num3 = 0.2f;
					if (age == CitizenAge.Child)
					{
						num4 = 10f;
						goto IL_026D;
					}
					if (age == CitizenAge.Teen)
					{
						num4 = 25f;
						goto IL_026D;
					}
					if (age == CitizenAge.Elderly)
					{
						num4 = 35f;
						goto IL_026D;
					}
					num4 = 35f;
					goto IL_026D;
				case LeisureType.Entertainment:
					num2 = 10f;
					num3 = 0.3f;
					if (age == CitizenAge.Child)
					{
						num4 = 0f;
						goto IL_026D;
					}
					if (age == CitizenAge.Teen)
					{
						num4 = 45f;
						goto IL_026D;
					}
					if (age == CitizenAge.Elderly)
					{
						num4 = 10f;
						goto IL_026D;
					}
					num4 = 45f;
					goto IL_026D;
				case LeisureType.Commercial:
					num2 = 10f;
					num3 = 0.4f;
					if (age == CitizenAge.Child)
					{
						num4 = 20f;
						goto IL_026D;
					}
					if (age == CitizenAge.Teen)
					{
						num4 = 25f;
						goto IL_026D;
					}
					if (age == CitizenAge.Elderly)
					{
						num4 = 25f;
						goto IL_026D;
					}
					num4 = 30f;
					goto IL_026D;
				case LeisureType.CityIndoors:
				case LeisureType.CityPark:
				case LeisureType.CityBeach:
					num2 = 10f;
					num3 = 0f;
					if (age == CitizenAge.Child)
					{
						num4 = 30f;
					}
					else if (age == CitizenAge.Teen)
					{
						num4 = 25f;
					}
					else if (age == CitizenAge.Elderly)
					{
						num4 = 15f;
					}
					else
					{
						num4 = 30f;
					}
					if (type == LeisureType.CityIndoors)
					{
						num = 1f;
						goto IL_026D;
					}
					if (type == LeisureType.CityPark)
					{
						num = 2f * (1f - 0.95f * this.m_Weather);
						goto IL_026D;
					}
					num = 0.05f + 4f * math.saturate(0.35f - this.m_Weather) * math.saturate((this.m_Temperature - 20f) / 30f);
					goto IL_026D;
				case LeisureType.Travel:
					num2 = 1f;
					num3 = 0.5f;
					num = 0.5f + math.saturate((30f - this.m_Temperature) / 50f);
					if (age == CitizenAge.Child)
					{
						num4 = 15f;
						goto IL_026D;
					}
					if (age == CitizenAge.Teen)
					{
						num4 = 15f;
						goto IL_026D;
					}
					if (age == CitizenAge.Elderly)
					{
						num4 = 30f;
						goto IL_026D;
					}
					num4 = 40f;
					goto IL_026D;
				case LeisureType.Amenities:
					num2 = 1f;
					num3 = 0f;
					if (age == CitizenAge.Child)
					{
						num4 = 25f;
						goto IL_026D;
					}
					if (age == CitizenAge.Teen)
					{
						num4 = 20f;
						goto IL_026D;
					}
					if (age == CitizenAge.Elderly)
					{
						num4 = 25f;
						goto IL_026D;
					}
					num4 = 25f;
					goto IL_026D;
				}
				num2 = 0f;
				num3 = 0f;
				num4 = 0f;
				num = 0f;
				IL_026D:
                return num4 * num * num2 * m_SmallCityLeisure.Get().GetLeisureIncomeWeight(citizen, disposableIncome, affluenceIncome, num3);
            }
            private LeisureType SelectLeisureType(Entity citizen, Entity household, bool tourist, Citizen citizenData, ref Unity.Mathematics.Random random, bool trace, ref LeisureSearchInfo searchInfo) {
				if (tourist)
				{
					float num = random.NextFloat();
					searchInfo.m_ChanceRoll = num;
					if (num < this.m_LeisureConfig.m_TouristAttractionChance)
					{
						searchInfo.m_TypeSource = LeisureTypeSource.TouristAttractionChance;
						return LeisureType.Attractions;
					}
					if (num < this.m_LeisureConfig.m_TouristAttractionChance + this.m_LeisureConfig.m_LeisureDistrictChance)
					{
						searchInfo.m_TypeSource = LeisureTypeSource.DistrictChance;
						return LeisureUtils.GetRandomLeisureDistrictType(ref random);
					}
				}
				else
				{
					float num2 = random.NextFloat();
					searchInfo.m_ChanceRoll = num2;
					if (num2 < this.m_LeisureConfig.m_LeisureDistrictChance)
					{
						searchInfo.m_TypeSource = LeisureTypeSource.DistrictChance;
						return LeisureUtils.GetRandomLeisureDistrictType(ref random);
					}
				}
				int num3;
				int num4;
				if (this.TryGetLeisureIncomes(household, tourist, citizenData, out num3, out num4))
				{
					CitizenAge age = citizenData.GetAge();
					FixedList128Bytes<float> fixedList128Bytes = default(FixedList128Bytes<float>);
					for (int i = 0; i < 15; i++)
					{
                        float weight = this.GetWeight(citizen, (LeisureType)i, num3, num4, age);
                        fixedList128Bytes.Add(in weight);
					}
					searchInfo.m_IncomeRatio = (float)num3 / (float)num4;
					searchInfo.m_TypeSource = LeisureTypeSource.Weighted;
					LeisureType leisureType = LeisureSystem.LeisureJob.RollLeisureType(in fixedList128Bytes, ref random, trace, ref searchInfo);
					if (leisureType != LeisureType.Count)
					{
						return leisureType;
					}
				}
				global::UnityEngine.Debug.LogWarning("Leisure type randomization failed");
				searchInfo.m_TypeSource = LeisureTypeSource.Failed;
				return LeisureType.Count;
			}
            private LeisureType SelectAmenityLeisureType(Entity citizen, Entity household, bool tourist, Citizen citizenData, ref Unity.Mathematics.Random random, bool trace, ref LeisureSearchInfo searchInfo) {
				searchInfo.m_TypeSource = LeisureTypeSource.AmenityInDistrict;
				int num;
				int num2;
				if (this.TryGetLeisureIncomes(household, tourist, citizenData, out num, out num2))
				{
					CitizenAge age = citizenData.GetAge();
					FixedList128Bytes<float> fixedList128Bytes = default(FixedList128Bytes<float>);
					for (int i = 0; i < 15; i++)
					{
                        float num3 = LeisureUtils.IsAmenityLeisureType((LeisureType)i) ? this.GetWeight(citizen, (LeisureType)i, num, num2, age) : 0f;
                        fixedList128Bytes.Add(in num3);
					}
					searchInfo.m_IncomeRatio = (float)num / (float)num2;
					LeisureType leisureType = LeisureSystem.LeisureJob.RollLeisureType(in fixedList128Bytes, ref random, trace, ref searchInfo);
					if (leisureType != LeisureType.Count)
					{
						return leisureType;
					}
				}
				return LeisureType.Amenities;
			}
            private LeisureType SelectDistrictLeisureType(Entity citizen, Entity household, bool tourist, Citizen citizenData, ref Unity.Mathematics.Random random, bool trace, ref LeisureSearchInfo searchInfo) {
				searchInfo.m_TypeSource = LeisureTypeSource.InDistrict;
				int num;
				int num2;
				if (this.TryGetLeisureIncomes(household, tourist, citizenData, out num, out num2))
				{
					CitizenAge age = citizenData.GetAge();
					FixedList128Bytes<float> fixedList128Bytes = default(FixedList128Bytes<float>);
					float num3 = 0f;
					int num4 = 0;
					for (int i = 0; i < 15; i++)
					{
						LeisureType leisureType = (LeisureType)i;
                        float num5 = (LeisureUtils.IsMeetingLeisureType(leisureType) || LeisureUtils.IsAmenityLeisureType(leisureType))  ? 0f : this.GetWeight(citizen, leisureType, num, num2, age);
                        fixedList128Bytes.Add(in num5);
						if (num5 > 0f && !LeisureUtils.IsLeisureDistrictType(leisureType))
						{
							num3 += num5;
							num4++;
						}
					}
					float num6 = ((num4 > 0) ? (num3 / (float)num4) : 0f);
					for (int j = 0; j < fixedList128Bytes.Length; j++)
					{
						LeisureType leisureType2 = (LeisureType)j;
						if (LeisureUtils.IsLeisureDistrictType(leisureType2))
						{
							fixedList128Bytes[j] = num6;
						}
						ref FixedList128Bytes<float> ptr = ref fixedList128Bytes;
						int num7 = j;
						ptr[num7] *= this.m_LeisureConfig.GetDistrictLeisureTypeMultiplier(leisureType2);
					}
					searchInfo.m_IncomeRatio = (float)num / (float)num2;
					LeisureType leisureType3 = LeisureSystem.LeisureJob.RollLeisureType(in fixedList128Bytes, ref random, trace, ref searchInfo);
					if (leisureType3 != LeisureType.Count)
					{
						return leisureType3;
					}
				}
				return LeisureUtils.GetRandomLeisureDistrictType(ref random);
			}
			private bool TryGetLeisureIncomes(Entity household, bool tourist, Citizen citizenData, out int disposableIncome, out int affluenceIncome)
			{
				if (!this.m_Households.HasComponent(household) || !this.m_Resources.HasBuffer(household) || !this.m_HouseholdCitizens.HasBuffer(household))
				{
					disposableIncome = 0;
					affluenceIncome = 0;
					return false;
				}
				if (tourist)
				{
					disposableIncome = EconomyUtils.GetTouristDisposableIncome(citizenData, this.m_EconomyParameters, this.m_EconomyParameters.m_TouristTravelSpendMultiplier);
					affluenceIncome = EconomyUtils.GetAffluenceReferenceIncome(this.m_EconomyParameters);
				}
				else
				{
					PropertyRenter propertyRenter = (this.m_Renters.HasComponent(household) ? this.m_Renters[household] : default(PropertyRenter));
					disposableIncome = EconomyUtils.GetHouseholdDisposableIncome(this.m_Households[household], propertyRenter);
					affluenceIncome = EconomyUtils.GetAffluenceReferenceIncome(this.m_EconomyParameters) * this.m_HouseholdCitizens[household].Length;
				}
				return true;
			}
			private static LeisureType RollLeisureType(in FixedList128Bytes<float> weights, ref Unity.Mathematics.Random random, bool trace, ref LeisureSearchInfo searchInfo)
			{
				float num = 0f;
				for (int i = 0; i < weights.Length; i++)
				{
					num += weights[i];
				}
				float num2 = random.NextFloat();
				float num3 = num * num2;
				searchInfo.m_WeightRoll = num2;
				if (trace)
				{
					searchInfo.m_TypeWeights = weights;
				}
				for (int j = 0; j < weights.Length; j++)
				{
					if (weights[j] > 0f)
					{
						num3 -= weights[j];
						if (num3 <= 0.001f)
						{
							return (LeisureType)j;
						}
					}
				}
				return LeisureType.Count;
			}
            private LeisureType GetLeisureType(Entity citizen, int chunkIndex, Entity areaVisitorEntity, Entity household, bool tourist, Citizen citizenData, ref Unity.Mathematics.Random random, bool trace, ref LeisureSearchInfo searchInfo) {
				LeisureState leisureState = default(LeisureState);
				if (areaVisitorEntity != Entity.Null)
				{
					this.m_LeisureStates.TryGetComponent(areaVisitorEntity, out leisureState);
				}
				bool flag = leisureState.m_LeisureDistrict != Entity.Null;
				bool visitAmenities = leisureState.m_VisitAmenities;
				if (flag && this.HasEnteredLeisureDistrict(areaVisitorEntity) && (visitAmenities || (!this.LastVisitWasAmenity(areaVisitorEntity) && !leisureState.m_AmenityNotFound && this.ShouldVisitAmenities(leisureState.m_LeisureDistrict, ref random))))
				{
					leisureState.m_VisitAmenities = true;
					this.m_CommandBuffer.SetComponent<LeisureState>(chunkIndex, areaVisitorEntity, leisureState);
                    return this.SelectAmenityLeisureType(citizen, household, tourist, citizenData, ref random, trace, ref searchInfo);
                }
				if (flag)
				{
                    return this.SelectDistrictLeisureType(citizen, household, tourist, citizenData, ref random, trace, ref searchInfo);
                }
                return this.SelectLeisureType(citizen, household, tourist, citizenData, ref random, trace, ref searchInfo);
            }
			private void FindLeisure(int chunkIndex, Entity citizen, Entity household, Citizen citizenData, Entity areaVisitorEntity, in Leisure leisure, ref Unity.Mathematics.Random random, bool tourist)
			{
				bool flag = this.m_LeisureSearchInfos.HasComponent(citizen);
				LeisureSearchInfo leisureSearchInfo = new LeisureSearchInfo
				{
					m_SearchFrame = this.m_SimulationFrame
				};
                LeisureType leisureType = this.GetLeisureType(citizen, chunkIndex, areaVisitorEntity, household, tourist, citizenData, ref random, flag, ref leisureSearchInfo);
                leisureSearchInfo.m_Type = leisureType;
                // The 1.7 leisure counter ranges from 0 to 15 rather than 0 to 255.
                byte desire = (byte)(1 + math.clamp((15 - citizenData.GetLeisureCounter()) * 5 / 16, 0, 4));
                m_SmallCityLeisure.Get().SetDesiredLeisureType(citizen, leisureType, desire);
				DynamicBuffer<LeisureCandidate> dynamicBuffer;
				if (flag && this.m_LeisureCandidates.TryGetBuffer(citizen, out dynamicBuffer))
				{
					dynamicBuffer.Clear();
				}
				if (leisureType < LeisureType.Count)
				{
					DebugWatchCounters.Increment(this.m_RequestedLeisureTypes, (int)leisureType);
				}
				if (LeisureUtils.IsMeetingLeisureType(leisureType))
				{
					if (this.m_Purposes.HasComponent(citizen))
					{
						this.m_CommandBuffer.RemoveComponent<TravelPurpose>(chunkIndex, citizen);
					}
					this.m_MeetingQueue.Enqueue(new AddMeetingSystem.AddMeeting
					{
						m_Household = household,
						m_Type = leisureType
					});
					if (flag)
					{
						this.m_LeisureSearchInfos[citizen] = leisureSearchInfo;
						return;
					}
				}
				else
				{                    
                    m_SmallCityLeisure.Get().CreateDesiredProviderFound(citizen);
                    m_SmallCityLeisure.Get().CreateAvailableProviderFound(citizen);
                    m_SmallCityLeisure.Get().ResetProviderRejections(citizen);
                    this.m_CommandBuffer.AddComponent(chunkIndex, citizen, in this.m_PathfindTypes);
					this.m_CommandBuffer.SetComponent<PathInformation>(chunkIndex, citizen, new PathInformation
					{
						m_State = PathFlags.Pending
					});
					CreatureData creatureData;
					PseudoRandomSeed pseudoRandomSeed;
					Entity entity = ObjectEmergeSystem.SelectResidentPrefab(citizenData, this.m_HumanChunks, this.m_EntityType, ref this.m_CreatureDataType, ref this.m_ResidentDataType, out creatureData, out pseudoRandomSeed);
					HumanData humanData = default(HumanData);
					if (entity != Entity.Null)
					{
						humanData = this.m_PrefabHumanData[entity];
					}
					Household household2 = this.m_Households[household];
					DynamicBuffer<HouseholdCitizen> dynamicBuffer2 = this.m_HouseholdCitizens[household];
					PathfindWeights pathfindWeights = CitizenUtils.GetPathfindWeights(citizenData, household2, dynamicBuffer2.Length);
					float num = ((leisure.m_LastPossibleFrame > this.m_SimulationFrame) ? ((leisure.m_LastPossibleFrame - this.m_SimulationFrame) / 60f) : 0f);
					LeisureState leisureState;
					bool flag2 = areaVisitorEntity != Entity.Null && this.m_LeisureStates.TryGetComponent(areaVisitorEntity, out leisureState) && leisureState.m_LeisureDistrict != Entity.Null;
					float num2;
					float num3;
					float leisureMaxCost = this.m_TripPriorityParameters.GetLeisureMaxCost(citizenData, pathfindWeights.time, num, flag2, out num2, out num3);
                    if (m_SmallCityLeisure.Get().UsesNormalLeisure(citizen))
                        leisureMaxCost = num2;
                    PathfindParameters pathfindParameters = new PathfindParameters
					{
						m_MaxSpeed = 277.77777f,
						m_WalkSpeed = humanData.m_WalkSpeed,
						m_Weights = pathfindWeights,
						m_Methods = (PathMethod.Pedestrian | PathMethod.Taxi | RouteUtils.GetPublicTransportMethods(this.m_TimeOfDay, 0.020833334f)),
						m_TaxiIgnoredRules = VehicleUtils.GetIgnoredPathfindRulesTaxiDefaults(),
						m_MaxCost = leisureMaxCost
					};
					SetupQueueTarget setupQueueTarget = new SetupQueueTarget
					{
						m_Type = SetupTargetType.CurrentLocation,
						m_Methods = PathMethod.Pedestrian,
						m_RandomCost = 30f
					};
					SetupQueueTarget setupQueueTarget2 = new SetupQueueTarget
					{
						m_Type = SetupTargetType.Leisure,
						m_Methods = PathMethod.Pedestrian,
						m_Value = (int)leisureType,
						m_RandomCost = 30f,
						m_ActivityMask = creatureData.m_SupportedActivities,
						m_Entity = citizen
					};
					setupQueueTarget2.m_ActivityMask.m_Mask = setupQueueTarget2.m_ActivityMask.m_Mask | new ActivityMask(ActivityType.WaitingAccess).m_Mask;
					setupQueueTarget2.m_ActivityMask.m_Mask = setupQueueTarget2.m_ActivityMask.m_Mask & ~new ActivityMask(ActivityType.JoyRideSitting).m_Mask;
					PropertyRenter propertyRenter;
					if (this.m_PropertyRenters.TryGetComponent(household, out propertyRenter))
					{
						pathfindParameters.m_Authorization1 = propertyRenter.m_Property;
					}
					if (this.m_Workers.HasComponent(citizen))
					{
						Worker worker = this.m_Workers[citizen];
						if (this.m_PropertyRenters.HasComponent(worker.m_Workplace))
						{
							pathfindParameters.m_Authorization2 = this.m_PropertyRenters[worker.m_Workplace].m_Property;
						}
						else
						{
							pathfindParameters.m_Authorization2 = worker.m_Workplace;
						}
					}
					float num4 = 20f;
					CurrentDistrict currentDistrict;
					if (this.m_CurrentDistrictData.TryGetComponent(propertyRenter.m_Property, out currentDistrict))
					{
						CurrentOverlayDistrict currentOverlayDistrict = (this.m_CurrentOverlayDistricts.HasComponent(propertyRenter.m_Property) ? this.m_CurrentOverlayDistricts[propertyRenter.m_Property] : default(CurrentOverlayDistrict));
						AreaUtils.ApplyModifier(ref num4, currentDistrict, currentOverlayDistrict, this.m_DistrictModifiers, DistrictModifierType.BikeProbability);
					}
					bool flag3 = random.NextFloat(100f) < num4;
					if (this.m_CarKeepers.IsComponentEnabled(citizen))
					{
						Entity car = this.m_CarKeepers[citizen].m_Car;
						if (this.m_ParkedCarData.HasComponent(car))
						{
							PrefabRef prefabRef = this.m_PrefabRefs[car];
							ParkedCar parkedCar = this.m_ParkedCarData[car];
							CarData carData = this.m_PrefabCarData[prefabRef.m_Prefab];
							pathfindParameters.m_MaxSpeed.x = carData.m_MaxSpeed;
							pathfindParameters.m_ParkingTarget = parkedCar.m_Lane;
							pathfindParameters.m_ParkingDelta = parkedCar.m_CurvePosition;
							pathfindParameters.m_ParkingSize = VehicleUtils.GetParkingSize(car, ref this.m_PrefabRefs, ref this.m_ObjectGeometryData);
							pathfindParameters.m_Methods |= VehicleUtils.GetPathMethods(carData) | PathMethod.Parking;
							pathfindParameters.m_IgnoredRules = VehicleUtils.GetIgnoredPathfindRules(carData);
							Game.Vehicles.PersonalCar personalCar;
							if (this.m_PersonalCarData.TryGetComponent(car, out personalCar) && (personalCar.m_State & PersonalCarFlags.HomeTarget) == (PersonalCarFlags)0U)
							{
								pathfindParameters.m_PathfindFlags |= PathfindFlags.ParkingReset;
							}
						}
					}
					else if (this.m_BicycleOwners.IsComponentEnabled(citizen) && flag3)
					{
						Entity bicycle = this.m_BicycleOwners[citizen].m_Bicycle;
						PrefabRef prefabRef2;
						CurrentBuilding currentBuilding;
						if (!this.m_PrefabRefs.TryGetComponent(bicycle, out prefabRef2) && this.m_CurrentBuildings.TryGetComponent(citizen, out currentBuilding) && currentBuilding.m_CurrentBuilding == propertyRenter.m_Property)
						{
							Unity.Mathematics.Random pseudoRandom = citizenData.GetPseudoRandom((CitizenPseudoRandom)2761047266U);
							Entity entity2;
							prefabRef2.m_Prefab = this.m_PersonalCarSelectData.SelectVehiclePrefab(ref pseudoRandom, 1, 0, true, false, true, out entity2);
						}
						CarData carData2;
						ObjectGeometryData objectGeometryData;
						if (this.m_PrefabCarData.TryGetComponent(prefabRef2.m_Prefab, out carData2) && this.m_ObjectGeometryData.TryGetComponent(prefabRef2.m_Prefab, out objectGeometryData))
						{
							pathfindParameters.m_MaxSpeed.x = carData2.m_MaxSpeed;
							float num5;
							pathfindParameters.m_ParkingSize = VehicleUtils.GetParkingSize(objectGeometryData, out num5);
							pathfindParameters.m_Methods |= PathMethod.Bicycle | PathMethod.BicycleParking;
							pathfindParameters.m_IgnoredRules = VehicleUtils.GetIgnoredPathfindRulesBicycleDefaults();
							ParkedCar parkedCar2;
							if (this.m_ParkedCarData.TryGetComponent(bicycle, out parkedCar2))
							{
								pathfindParameters.m_ParkingTarget = parkedCar2.m_Lane;
								pathfindParameters.m_ParkingDelta = parkedCar2.m_CurvePosition;
								Game.Vehicles.PersonalCar personalCar2;
								if (this.m_PersonalCarData.TryGetComponent(bicycle, out personalCar2) && (personalCar2.m_State & PersonalCarFlags.HomeTarget) == (PersonalCarFlags)0U)
								{
									pathfindParameters.m_PathfindFlags |= PathfindFlags.ParkingReset;
								}
							}
							else
							{
								setupQueueTarget.m_Methods |= PathMethod.Bicycle;
								setupQueueTarget.m_RoadTypes |= RoadTypes.Bicycle;
							}
						}
					}
					SetupQueueItem setupQueueItem = new SetupQueueItem(citizen, pathfindParameters, setupQueueTarget, setupQueueTarget2);
					this.m_PathfindQueue.Enqueue(setupQueueItem);
					if (flag)
					{
						leisureSearchInfo.m_Pathfind = true;
						leisureSearchInfo.m_InsideLeisureDistrict = flag2;
						leisureSearchInfo.m_Methods = pathfindParameters.m_Methods;
						leisureSearchInfo.m_PathfindWeights = pathfindWeights.m_Value;
						leisureSearchInfo.m_PriorityMaxCost = num2;
						leisureSearchInfo.m_TimeMaxCost = num3;
						leisureSearchInfo.m_MaxCost = pathfindParameters.m_MaxCost;
						this.m_LeisureSearchInfos[citizen] = leisureSearchInfo;
					}
				}
			}
			private void ResetVisitorTargetState(int unfilteredChunkIndex, Entity visitorEntity, float travelDistance = 0f)
			{
				LeisureState leisureState;
				if (this.m_LeisureStates.TryGetComponent(visitorEntity, out leisureState))
				{
					leisureState.m_FirstUpdateAtTarget = true;
					leisureState.m_PendingTravelDistance = travelDistance;
					this.m_CommandBuffer.SetComponent<LeisureState>(unfilteredChunkIndex, visitorEntity, leisureState);
				}
			}
			private void RetargetLeisureDistrict(int unfilteredChunkIndex, Entity entity, Entity visitorEntity, ref Leisure leisure)
			{
				this.m_AreaVisitorEventQueue.Enqueue(new AreaVisitorEvent
				{
					m_Citizen = entity,
					m_Provider = leisure.m_TargetAgent,
					m_Action = AreaVisitorActionType.FinishStop,
					m_Source = AreaVisitorEventSource.Leisure
				});
				leisure.m_TargetAgent = Entity.Null;
				this.m_CommandBuffer.RemoveComponent<Target>(unfilteredChunkIndex, entity);
				this.ResetVisitorTargetState(unfilteredChunkIndex, visitorEntity, 0f);
			}
			private void EnterLeisureDistrict(int unfilteredChunkIndex, Entity entity, Entity provider, Entity visitorEntity, uint lastPossibleFrame, bool isAmenity, ref LeisureState leisureState)
			{
				DynamicBuffer<VisitedLeisures> dynamicBuffer;
				if (this.m_VisitedLeisures.TryGetBuffer(visitorEntity, out dynamicBuffer))
				{
					bool flag = dynamicBuffer.Length == 0;
					dynamicBuffer.Add(new VisitedLeisures
					{
						m_Entity = provider,
						m_IsAmenity = isAmenity,
						m_TravelDistance = leisureState.m_PendingTravelDistance,
						m_Occupancy = this.GetProviderOccupancy(provider)
					});
					if (flag)
					{
						leisureState.m_EntryFee = this.GetEntryFee(leisureState.m_LeisureDistrict);
						this.m_AreaVisitorEventQueue.Enqueue(new AreaVisitorEvent
						{
							m_Citizen = entity,
							m_Provider = provider,
							m_Action = AreaVisitorActionType.Enter,
							m_Source = AreaVisitorEventSource.Leisure,
							m_EntryFee = leisureState.m_EntryFee
						});
						leisureState.m_TargetVisitCount = (byte)this.SelectTargetVisitCount(lastPossibleFrame);
					}
					leisureState.m_LeisureChangeFrame = (isAmenity ? (this.m_SimulationFrame + (uint)this.m_LeisureConfig.m_MinVisitDuration) : this.CalculateLeisureChangeFrame((int)leisureState.m_TargetVisitCount, this.CountTargetVisits(dynamicBuffer), lastPossibleFrame));
				}
				else
				{
					leisureState.m_LeisureChangeFrame = uint.MaxValue;
				}
				leisureState.m_FirstUpdateAtTarget = false;
				leisureState.m_VisitAmenities = false;
				leisureState.m_PendingTravelDistance = 0f;
				this.m_CommandBuffer.SetComponent<LeisureState>(unfilteredChunkIndex, visitorEntity, leisureState);
			}
			private int GetEntryFee(Entity district)
			{
				DynamicBuffer<Policy> dynamicBuffer;
				if (!this.m_Policies.TryGetBuffer(district, out dynamicBuffer))
				{
					return 0;
				}
				return OverlayDistrictUtils.CalculateEntryFee(dynamicBuffer, in this.m_LeisureConfig, in this.m_LeisureDistrictConfig, in this.m_ParkTierDatas);
			}
			private float GetProviderOccupancy(Entity provider)
			{
				VisitLocationContext visitLocationContext = this.BuildVisitLocationContext();
				PrefabRef prefabRef;
				float num;
				if (!this.m_PrefabRefs.TryGetComponent(provider, out prefabRef) || !LeisureUtils.TryGetProviderOccupancy(provider, prefabRef.m_Prefab, ref visitLocationContext, out num))
				{
					return 0f;
				}
				return num;
			}
			private AreaVisitorEventReason GetNothingOfferedReason(Entity visitorEntity, bool visitAmenities)
			{
				if (visitAmenities)
				{
					return AreaVisitorEventReason.AmenitiesNotFound;
				}
				LeisureState leisureState;
				DynamicBuffer<LeisureDistrictProvider> dynamicBuffer;
				DynamicBuffer<VisitedLeisures> dynamicBuffer2;
				if (!this.m_LeisureStates.TryGetComponent(visitorEntity, out leisureState) || !this.m_DistrictProviders.TryGetBuffer(leisureState.m_LeisureDistrict, out dynamicBuffer) || !this.m_VisitedLeisures.TryGetBuffer(visitorEntity, out dynamicBuffer2))
				{
					return AreaVisitorEventReason.NothingLeftToVisit;
				}
				VisitLocationContext visitLocationContext = this.BuildVisitLocationContext();
				for (int i = 0; i < dynamicBuffer.Length; i++)
				{
					Entity provider = dynamicBuffer[i].m_Provider;
					PrefabRef prefabRef;
					float num;
					if (!LeisureSystem.LeisureJob.HasVisited(dynamicBuffer2, provider) && this.m_PrefabRefs.TryGetComponent(provider, out prefabRef) && LeisureUtils.TryGetProviderOccupancy(provider, prefabRef.m_Prefab, ref visitLocationContext, out num) && num >= this.m_CapacityHardCapMultiplier)
					{
						return AreaVisitorEventReason.BuildingsFull;
					}
				}
				return AreaVisitorEventReason.NothingLeftToVisit;
			}
			private static bool HasVisited(DynamicBuffer<VisitedLeisures> visitedLeisures, Entity provider)
			{
				for (int i = 0; i < visitedLeisures.Length; i++)
				{
					if (visitedLeisures[i].m_Entity == provider)
					{
						return true;
					}
				}
				return false;
			}
			private VisitLocationContext BuildVisitLocationContext()
			{
				return new VisitLocationContext
				{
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
			private bool TryResolveLeisureDistrictOf(int unfilteredChunkIndex, Entity entity, Entity visitorEntity)
			{
				LeisureState leisureState;
				return visitorEntity == Entity.Null || !this.m_LeisureStates.TryGetComponent(visitorEntity, out leisureState) || this.TryResolveLeisureDistrict(unfilteredChunkIndex, entity, visitorEntity, ref leisureState);
			}
			private bool TryResolveLeisureDistrict(int unfilteredChunkIndex, Entity entity, Entity visitorEntity, ref LeisureState leisureState)
			{
				if (leisureState.m_LeisureDistrict == Entity.Null || this.m_LeisureDistricts.HasComponent(leisureState.m_LeisureDistrict))
				{
					return true;
				}
				CurrentBuilding currentBuilding;
				CurrentOverlayDistrict overlayDistrict = AreaUtils.GetOverlayDistrict(this.m_CurrentBuildings.TryGetComponent(entity, out currentBuilding) ? currentBuilding.m_CurrentBuilding : Entity.Null, ref this.m_CurrentOverlayDistricts, ref this.m_PropertyRenters);
				if (overlayDistrict.m_District == Entity.Null || !this.m_LeisureDistricts.HasComponent(overlayDistrict.m_District))
				{
					return false;
				}
				leisureState.m_LeisureDistrict = overlayDistrict.m_District;
				this.m_CommandBuffer.SetComponent<LeisureState>(unfilteredChunkIndex, visitorEntity, leisureState);
				return true;
			}
			private int SelectTargetVisitCount(uint lastPossibleFrame)
			{
				uint num = ((lastPossibleFrame > this.m_SimulationFrame) ? (lastPossibleFrame - this.m_SimulationFrame) : 0U);
				return math.clamp((int)this.m_LeisureConfig.GetPlannableVisitCount(num / 60f), 1, math.max(1, this.m_LeisureConfig.m_MaxPlannedVisits));
			}
			private int CountTargetVisits(DynamicBuffer<VisitedLeisures> visitedLeisures)
			{
				int num = 0;
				for (int i = 0; i < visitedLeisures.Length; i++)
				{
					if (!visitedLeisures[i].m_IsAmenity)
					{
						num++;
					}
				}
				return num;
			}
			private bool HasFinishedPlannedVisits(Entity visitorEntity, in LeisureState leisureState)
			{
				DynamicBuffer<VisitedLeisures> dynamicBuffer;
				return this.m_VisitedLeisures.TryGetBuffer(visitorEntity, out dynamicBuffer) && this.CountTargetVisits(dynamicBuffer) >= (int)leisureState.m_TargetVisitCount;
			}
			private bool ShouldVisitAmenities(Entity district, ref Unity.Mathematics.Random random)
			{
				float amenitiesChance = this.m_LeisureConfig.m_AmenitiesChance;
				DynamicBuffer<DistrictModifier> dynamicBuffer;
				if (this.m_DistrictModifiers.TryGetBuffer(district, out dynamicBuffer))
				{
					AreaUtils.ApplyModifier(ref amenitiesChance, dynamicBuffer, DistrictModifierType.AmenityNeed);
				}
				return random.NextFloat() < amenitiesChance;
			}
			private bool LastVisitWasAmenity(Entity visitorEntity)
			{
				DynamicBuffer<VisitedLeisures> dynamicBuffer;
				return visitorEntity != Entity.Null && this.m_VisitedLeisures.TryGetBuffer(visitorEntity, out dynamicBuffer) && dynamicBuffer.Length > 0 && dynamicBuffer[dynamicBuffer.Length - 1].m_IsAmenity;
			}
			private bool HasEnteredLeisureDistrict(Entity visitorEntity)
			{
				DynamicBuffer<VisitedLeisures> dynamicBuffer;
				return visitorEntity != Entity.Null && this.m_VisitedLeisures.TryGetBuffer(visitorEntity, out dynamicBuffer) && dynamicBuffer.Length > 0;
			}
			private uint CalculateLeisureChangeFrame(int targetVisitCount, int visitedCount, uint lastPossibleFrame)
			{
				int num = math.max(0, targetVisitCount - visitedCount);
				uint num2 = math.min(((lastPossibleFrame > this.m_SimulationFrame) ? (lastPossibleFrame - this.m_SimulationFrame) : 0U) / (uint)(num + 1), (uint)(this.m_LeisureConfig.m_VisitDuration * 60f));
				if (num2 < (uint)this.m_LeisureConfig.m_MinVisitDuration)
				{
					num2 = (uint)this.m_LeisureConfig.m_MinVisitDuration;
				}
				return this.m_SimulationFrame + num2;
			}
			private void LeaveLeisureDistrict(int unfilteredChunkIndex, Entity entity, Entity visitorEntity, Entity provider, AreaVisitorEventReason reason, bool isAreaVisitorEnabled, uint lastPossibleFrame)
			{
				if (isAreaVisitorEnabled)
				{
					this.m_AreaVisitorEventQueue.Enqueue(new AreaVisitorEvent
					{
						m_Citizen = entity,
						m_Provider = provider,
						m_Action = AreaVisitorActionType.Leave,
						m_Reason = reason,
						m_Source = AreaVisitorEventSource.Leisure,
						m_LastPossibleFrameAtLeave = lastPossibleFrame
					});
				}
			}
			private void ReportRoundTripTooLong(Entity entity, Entity destination)
			{
				this.m_AreaVisitorEventQueue.Enqueue(new AreaVisitorEvent
				{
					m_Citizen = entity,
					m_Provider = destination,
					m_Action = AreaVisitorActionType.Target,
					m_Source = AreaVisitorEventSource.Leisure
				});
				this.m_AreaVisitorEventQueue.Enqueue(new AreaVisitorEvent
				{
					m_Citizen = entity,
					m_Provider = destination,
					m_Action = AreaVisitorActionType.LeaveBeforeEnter,
					m_Reason = AreaVisitorEventReason.RoundTripTooLong,
					m_Source = AreaVisitorEventSource.Leisure
				});
			}
			private void InitLeisureDistrictVisitor(int unfilteredChunkIndex, Entity entity, Entity destination, CurrentOverlayDistrict overlayDistrict, LeisureTravelMethod travelMethod, ref AreaVisitor areaVisitor)
			{
				if (this.m_LeisureStates.HasComponent(areaVisitor.m_VisitorEntity) && !this.m_Deleteds.HasComponent(areaVisitor.m_VisitorEntity))
				{
					this.m_CommandBuffer.AddComponent<Deleted>(unfilteredChunkIndex, areaVisitor.m_VisitorEntity);
				}
				Entity entity2 = this.m_CommandBuffer.CreateEntity(unfilteredChunkIndex, this.m_LeisureAreaVisitorArchetype);
				LeisureState leisureState = new LeisureState
				{
					m_LeisureDistrict = overlayDistrict.m_District,
					m_FirstUpdateAtTarget = true,
					m_TravelMethod = travelMethod
				};
				this.m_CommandBuffer.SetComponent<LeisureState>(unfilteredChunkIndex, entity2, leisureState);
				this.m_CommandBuffer.AddBuffer<VisitedLeisures>(unfilteredChunkIndex, entity2);
				areaVisitor.m_VisitorEntity = entity2;
				this.m_CommandBuffer.SetComponent<AreaVisitor>(unfilteredChunkIndex, entity, areaVisitor);
				this.m_CommandBuffer.SetComponentEnabled<AreaVisitor>(unfilteredChunkIndex, entity, true);
				this.m_AreaVisitorEventQueue.Enqueue(new AreaVisitorEvent
				{
					m_Citizen = entity,
					m_Provider = destination,
					m_Action = AreaVisitorActionType.Target,
					m_Source = AreaVisitorEventSource.Leisure
				});
			}
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}
			public ComponentTypeHandle<Leisure> m_LeisureType;
			[ReadOnly]
			public EntityTypeHandle m_EntityType;
			[ReadOnly]
			public ComponentTypeHandle<HouseholdMember> m_HouseholdMemberType;
			[ReadOnly]
			public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;
			public BufferTypeHandle<TripNeeded> m_TripType;
			[ReadOnly]
			public ComponentTypeHandle<CreatureData> m_CreatureDataType;
			[ReadOnly]
			public ComponentTypeHandle<ResidentData> m_ResidentDataType;
			public ComponentTypeHandle<AreaVisitor> m_AreaVisitorType;
			[ReadOnly]
			public ComponentTypeHandle<EngagedInActivity> m_EngagedInActivityType;
			[ReadOnly]
			public ComponentLookup<PathInformation> m_PathInfos;
			[ReadOnly]
			public ComponentLookup<PropertyRenter> m_PropertyRenters;
			[ReadOnly]
			public ComponentLookup<Target> m_Targets;
			[ReadOnly]
			public ComponentLookup<CarKeeper> m_CarKeepers;
			[ReadOnly]
			public ComponentLookup<BicycleOwner> m_BicycleOwners;
			[ReadOnly]
			public ComponentLookup<ParkedCar> m_ParkedCarData;
			[ReadOnly]
			public ComponentLookup<Game.Vehicles.PersonalCar> m_PersonalCarData;
			[ReadOnly]
			public ComponentLookup<CurrentBuilding> m_CurrentBuildings;
			[ReadOnly]
			public ComponentLookup<Building> m_BuildingData;
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_PrefabRefs;
			[ReadOnly]
			public ComponentLookup<LeisureProviderData> m_LeisureProviderDatas;
			public LeisurePointsContext m_LeisurePoints;
			[ReadOnly]
			public BufferLookup<Efficiency> m_Efficiencies;
			[ReadOnly]
			public ComponentLookup<Owner> m_Owners;
			[ReadOnly]
			public ComponentLookup<Worker> m_Workers;
			[ReadOnly]
			public ComponentLookup<Game.Citizens.Student> m_Students;
			[ReadOnly]
			public BufferLookup<Game.Economy.Resources> m_Resources;
			[ReadOnly]
			public ComponentLookup<Household> m_Households;
			[ReadOnly]
			public ComponentLookup<PropertyRenter> m_Renters;
			[NativeDisableParallelForRestriction]
			public ComponentLookup<Citizen> m_CitizenDatas;
			[ReadOnly]
			public BufferLookup<HouseholdCitizen> m_HouseholdCitizens;
			[ReadOnly]
			public ComponentLookup<CarData> m_PrefabCarData;
			[ReadOnly]
			public ComponentLookup<ObjectGeometryData> m_ObjectGeometryData;
			[ReadOnly]
			public ComponentLookup<HumanData> m_PrefabHumanData;
			[ReadOnly]
			public ComponentLookup<TravelPurpose> m_Purposes;
			[ReadOnly]
			public ComponentLookup<OutsideConnectionData> m_OutsideConnectionDatas;
			[ReadOnly]
			public ComponentLookup<TouristHousehold> m_TouristHouseholds;
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> m_IndustrialProcesses;
			[ReadOnly]
			public ComponentLookup<ServiceAvailable> m_ServiceAvailables;
			[ReadOnly]
			public ComponentLookup<Population> m_PopulationData;
			[ReadOnly]
			public ComponentLookup<CurrentDistrict> m_CurrentDistrictData;
			[ReadOnly]
			public BufferLookup<DistrictModifier> m_DistrictModifiers;
			public EconomyParameterData m_EconomyParameters;
			public LeisureServiceUseContext m_ServiceUseContext;
			[ReadOnly]
			public ComponentLookup<LeisureState> m_LeisureStates;
			[ReadOnly]
			public ComponentLookup<Deleted> m_Deleteds;
			[ReadOnly]
			public BufferLookup<LocationVisitor> m_LocationVisitors;
			[ReadOnly]
			public ComponentLookup<VisitLocationData> m_VisitLocationDatas;
			[ReadOnly]
			public ComponentLookup<VisitLocationPerCellData> m_VisitLocationPerCellDatas;
			[ReadOnly]
			public ComponentLookup<BuildingData> m_BuildingPrefabDatas;
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> m_BuildingPropertyDatas;
			[ReadOnly]
			public BufferLookup<InstalledUpgrade> m_InstalledUpgrades;
			[ReadOnly]
			public BufferLookup<RideVisitors> m_RideVisitors;
			[ReadOnly]
			public ComponentLookup<AmusementRideData> m_AmusementRideDatas;
			[ReadOnly]
			public ComponentLookup<Game.Buildings.AmusementRideBuilding> m_RideBuildings;
			[NativeDisableParallelForRestriction]
			public BufferLookup<VisitedLeisures> m_VisitedLeisures;
			[NativeDisableParallelForRestriction]
			public ComponentLookup<LeisureSearchInfo> m_LeisureSearchInfos;
			[NativeDisableParallelForRestriction]
			public ComponentLookup<LeisureSearchResult> m_LeisureSearchResults;
			[NativeDisableParallelForRestriction]
			public BufferLookup<LeisureCandidate> m_LeisureCandidates;
			[NativeDisableParallelForRestriction]
			public BufferLookup<LeisureStayRoll> m_LeisureStayRolls;
			[ReadOnly]
			public ComponentLookup<CurrentOverlayDistrict> m_CurrentOverlayDistricts;
			[ReadOnly]
			public ComponentLookup<LeisureDistrict> m_LeisureDistricts;
			[ReadOnly]
			public BufferLookup<LeisureDistrictProvider> m_DistrictProviders;
			[ReadOnly]
			public BufferLookup<Policy> m_Policies;
			[ReadOnly]
			public ComponentLookup<ParkTierData> m_ParkTierDatas;
			[ReadOnly]
			public EntityArchetype m_LeisureAreaVisitorArchetype;
			[ReadOnly]
			public RandomSeed m_RandomSeed;
			[ReadOnly]
			public ComponentTypeSet m_PathfindTypes;
			[ReadOnly]
			public NativeList<ArchetypeChunk> m_HumanChunks;
			[ReadOnly]
			public PersonalCarSelectData m_PersonalCarSelectData;
			public TripPriorityParametersData m_TripPriorityParameters;
			public LeisureConfigData m_LeisureConfig;
			public LeisureDistrictConfigData m_LeisureDistrictConfig;
			public float m_CapacityHardCapMultiplier;
			public EntityCommandBuffer.ParallelWriter m_CommandBuffer;
			public NativeQueue<SetupQueueItem>.ParallelWriter m_PathfindQueue;
			public NativeQueue<LeisureEvent>.ParallelWriter m_LeisureQueue;
			public NativeQueue<AreaVisitorEvent>.ParallelWriter m_AreaVisitorEventQueue;
			public NativeQueue<LeisureInflow>.ParallelWriter m_LeisureInflowQueue;
			public NativeQueue<AddMeetingSystem.AddMeeting>.ParallelWriter m_MeetingQueue;
			[ReadOnly]
			public NativeArray<int> m_RequestedLeisureTypes;
			[ReadOnly]
			public NativeArray<int> m_ResultLeisureTypes;
			[ReadOnly]
			public NativeArray<int> m_SearchOutcomes;
			[ReadOnly]
			public NativeArray<int> m_SearchTargetAvailability;
			[ReadOnly]
			public NativeArray<int> m_OutsideSearchTargetAvailability;
			public uint m_SimulationFrame;
			public uint m_UpdateFrameIndex;
			public float m_TimeOfDay;
			public float m_Weather;
			public float m_Temperature;
			public Entity m_PopulationEntity;
			public TimeData m_TimeData;
		}
		private struct TypeHandle
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Citizens_Leisure_RW_ComponentTypeHandle = state.GetComponentTypeHandle<Leisure>(false);
				this.__Game_Citizens_HouseholdMember_RO_ComponentTypeHandle = state.GetComponentTypeHandle<HouseholdMember>(true);
				this.__Game_Simulation_UpdateFrame_SharedComponentTypeHandle = state.GetSharedComponentTypeHandle<UpdateFrame>();
				this.__Game_Citizens_TripNeeded_RW_BufferTypeHandle = state.GetBufferTypeHandle<TripNeeded>(false);
				this.__Game_Prefabs_CreatureData_RO_ComponentTypeHandle = state.GetComponentTypeHandle<CreatureData>(true);
				this.__Game_Prefabs_ResidentData_RO_ComponentTypeHandle = state.GetComponentTypeHandle<ResidentData>(true);
				this.__Game_Citizens_AreaVisitor_RW_ComponentTypeHandle = state.GetComponentTypeHandle<AreaVisitor>(false);
				this.__Game_Citizens_EngagedInActivity_RO_ComponentTypeHandle = state.GetComponentTypeHandle<EngagedInActivity>(true);
				this.__Game_Pathfind_PathInformation_RO_ComponentLookup = state.GetComponentLookup<PathInformation>(true);
				this.__Game_Citizens_CurrentBuilding_RO_ComponentLookup = state.GetComponentLookup<CurrentBuilding>(true);
				this.__Game_Buildings_Building_RO_ComponentLookup = state.GetComponentLookup<Building>(true);
				this.__Game_Buildings_PropertyRenter_RO_ComponentLookup = state.GetComponentLookup<PropertyRenter>(true);
				this.__Game_Citizens_CarKeeper_RO_ComponentLookup = state.GetComponentLookup<CarKeeper>(true);
				this.__Game_Citizens_BicycleOwner_RO_ComponentLookup = state.GetComponentLookup<BicycleOwner>(true);
				this.__Game_Vehicles_ParkedCar_RO_ComponentLookup = state.GetComponentLookup<ParkedCar>(true);
				this.__Game_Vehicles_PersonalCar_RO_ComponentLookup = state.GetComponentLookup<Game.Vehicles.PersonalCar>(true);
				this.__Game_Common_Target_RO_ComponentLookup = state.GetComponentLookup<Target>(true);
				this.__Game_Prefabs_PrefabRef_RO_ComponentLookup = state.GetComponentLookup<PrefabRef>(true);
				this.__Game_Prefabs_LeisureProviderData_RO_ComponentLookup = state.GetComponentLookup<LeisureProviderData>(true);
				this.__Game_Buildings_Efficiency_RO_BufferLookup = state.GetBufferLookup<Efficiency>(true);
				this.__Game_Common_Owner_RO_ComponentLookup = state.GetComponentLookup<Owner>(true);
				this.__Game_Citizens_Student_RO_ComponentLookup = state.GetComponentLookup<Game.Citizens.Student>(true);
				this.__Game_Citizens_Worker_RO_ComponentLookup = state.GetComponentLookup<Worker>(true);
				this.__Game_Citizens_Household_RO_ComponentLookup = state.GetComponentLookup<Household>(true);
				this.__Game_Economy_Resources_RO_BufferLookup = state.GetBufferLookup<Game.Economy.Resources>(true);
				this.__Game_Citizens_Citizen_RW_ComponentLookup = state.GetComponentLookup<Citizen>(false);
				this.__Game_Prefabs_CarData_RO_ComponentLookup = state.GetComponentLookup<CarData>(true);
				this.__Game_Prefabs_ObjectGeometryData_RO_ComponentLookup = state.GetComponentLookup<ObjectGeometryData>(true);
				this.__Game_Prefabs_HumanData_RO_ComponentLookup = state.GetComponentLookup<HumanData>(true);
				this.__Game_Citizens_TravelPurpose_RO_ComponentLookup = state.GetComponentLookup<TravelPurpose>(true);
				this.__Game_Prefabs_OutsideConnectionData_RO_ComponentLookup = state.GetComponentLookup<OutsideConnectionData>(true);
				this.__Game_Citizens_TouristHousehold_RO_ComponentLookup = state.GetComponentLookup<TouristHousehold>(true);
				this.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup = state.GetComponentLookup<IndustrialProcessData>(true);
				this.__Game_Companies_ServiceAvailable_RO_ComponentLookup = state.GetComponentLookup<ServiceAvailable>(true);
				this.__Game_City_Population_RO_ComponentLookup = state.GetComponentLookup<Population>(true);
				this.__Game_Citizens_HouseholdCitizen_RO_BufferLookup = state.GetBufferLookup<HouseholdCitizen>(true);
				this.__Game_Areas_CurrentDistrict_RO_ComponentLookup = state.GetComponentLookup<CurrentDistrict>(true);
				this.__Game_Areas_DistrictModifier_RO_BufferLookup = state.GetBufferLookup<DistrictModifier>(true);
				this.__Game_Companies_WorkProvider_RO_ComponentLookup = state.GetComponentLookup<WorkProvider>(true);
				this.__Game_Prefabs_WorkplaceData_RO_ComponentLookup = state.GetComponentLookup<WorkplaceData>(true);
				this.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup = state.GetComponentLookup<SpawnableBuildingData>(true);
				this.__Game_Prefabs_ResourceData_RO_ComponentLookup = state.GetComponentLookup<ResourceData>(true);
				this.__Game_Citizens_LeisureState_RO_ComponentLookup = state.GetComponentLookup<LeisureState>(true);
				this.__Game_Common_Deleted_RO_ComponentLookup = state.GetComponentLookup<Deleted>(true);
				this.__Game_Buildings_LocationVisitor_RO_BufferLookup = state.GetBufferLookup<LocationVisitor>(true);
				this.__Game_Prefabs_VisitLocationData_RO_ComponentLookup = state.GetComponentLookup<VisitLocationData>(true);
				this.__Game_Prefabs_VisitLocationPerCellData_RO_ComponentLookup = state.GetComponentLookup<VisitLocationPerCellData>(true);
				this.__Game_Prefabs_BuildingData_RO_ComponentLookup = state.GetComponentLookup<BuildingData>(true);
				this.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup = state.GetComponentLookup<BuildingPropertyData>(true);
				this.__Game_Buildings_InstalledUpgrade_RO_BufferLookup = state.GetBufferLookup<InstalledUpgrade>(true);
				this.__Game_Buildings_RideVisitors_RO_BufferLookup = state.GetBufferLookup<RideVisitors>(true);
				this.__Game_Prefabs_AmusementRideData_RO_ComponentLookup = state.GetComponentLookup<AmusementRideData>(true);
				this.__Game_Buildings_AmusementRideBuilding_RO_ComponentLookup = state.GetComponentLookup<Game.Buildings.AmusementRideBuilding>(true);
				this.__Game_Citizens_VisitedLeisures_RW_BufferLookup = state.GetBufferLookup<VisitedLeisures>(false);
				this.__Game_Citizens_LeisureSearchInfo_RW_ComponentLookup = state.GetComponentLookup<LeisureSearchInfo>(false);
				this.__Game_Citizens_LeisureSearchResult_RW_ComponentLookup = state.GetComponentLookup<LeisureSearchResult>(false);
				this.__Game_Citizens_LeisureCandidate_RW_BufferLookup = state.GetBufferLookup<LeisureCandidate>(false);
				this.__Game_Citizens_LeisureStayRoll_RW_BufferLookup = state.GetBufferLookup<LeisureStayRoll>(false);
				this.__Game_Areas_CurrentOverlayDistrict_RO_ComponentLookup = state.GetComponentLookup<CurrentOverlayDistrict>(true);
				this.__Game_Areas_LeisureDistrict_RO_ComponentLookup = state.GetComponentLookup<LeisureDistrict>(true);
				this.__Game_Areas_LeisureDistrictProvider_RO_BufferLookup = state.GetBufferLookup<LeisureDistrictProvider>(true);
				this.__Game_Policies_Policy_RO_BufferLookup = state.GetBufferLookup<Policy>(true);
				this.__Game_Prefabs_ParkTierData_RO_ComponentLookup = state.GetComponentLookup<ParkTierData>(true);
				this.__Game_Companies_ServiceAvailable_RW_ComponentLookup = state.GetComponentLookup<ServiceAvailable>(false);
				this.__Game_Economy_Resources_RW_BufferLookup = state.GetBufferLookup<Game.Economy.Resources>(false);
				this.__Game_Citizens_HouseholdMember_RO_ComponentLookup = state.GetComponentLookup<HouseholdMember>(true);
				this.__Game_Companies_ServiceCompanyData_RO_ComponentLookup = state.GetComponentLookup<ServiceCompanyData>(true);
			}
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;
			public ComponentTypeHandle<Leisure> __Game_Citizens_Leisure_RW_ComponentTypeHandle;
			[ReadOnly]
			public ComponentTypeHandle<HouseholdMember> __Game_Citizens_HouseholdMember_RO_ComponentTypeHandle;
			public SharedComponentTypeHandle<UpdateFrame> __Game_Simulation_UpdateFrame_SharedComponentTypeHandle;
			public BufferTypeHandle<TripNeeded> __Game_Citizens_TripNeeded_RW_BufferTypeHandle;
			[ReadOnly]
			public ComponentTypeHandle<CreatureData> __Game_Prefabs_CreatureData_RO_ComponentTypeHandle;
			[ReadOnly]
			public ComponentTypeHandle<ResidentData> __Game_Prefabs_ResidentData_RO_ComponentTypeHandle;
			public ComponentTypeHandle<AreaVisitor> __Game_Citizens_AreaVisitor_RW_ComponentTypeHandle;
			[ReadOnly]
			public ComponentTypeHandle<EngagedInActivity> __Game_Citizens_EngagedInActivity_RO_ComponentTypeHandle;
			[ReadOnly]
			public ComponentLookup<PathInformation> __Game_Pathfind_PathInformation_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<CurrentBuilding> __Game_Citizens_CurrentBuilding_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<Building> __Game_Buildings_Building_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<PropertyRenter> __Game_Buildings_PropertyRenter_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<CarKeeper> __Game_Citizens_CarKeeper_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<BicycleOwner> __Game_Citizens_BicycleOwner_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<ParkedCar> __Game_Vehicles_ParkedCar_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<Game.Vehicles.PersonalCar> __Game_Vehicles_PersonalCar_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<Target> __Game_Common_Target_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<LeisureProviderData> __Game_Prefabs_LeisureProviderData_RO_ComponentLookup;
			[ReadOnly]
			public BufferLookup<Efficiency> __Game_Buildings_Efficiency_RO_BufferLookup;
			[ReadOnly]
			public ComponentLookup<Owner> __Game_Common_Owner_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<Game.Citizens.Student> __Game_Citizens_Student_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<Worker> __Game_Citizens_Worker_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<Household> __Game_Citizens_Household_RO_ComponentLookup;
			[ReadOnly]
			public BufferLookup<Game.Economy.Resources> __Game_Economy_Resources_RO_BufferLookup;
			public ComponentLookup<Citizen> __Game_Citizens_Citizen_RW_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<CarData> __Game_Prefabs_CarData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<ObjectGeometryData> __Game_Prefabs_ObjectGeometryData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<HumanData> __Game_Prefabs_HumanData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<TravelPurpose> __Game_Citizens_TravelPurpose_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<OutsideConnectionData> __Game_Prefabs_OutsideConnectionData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<TouristHousehold> __Game_Citizens_TouristHousehold_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> __Game_Prefabs_IndustrialProcessData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<ServiceAvailable> __Game_Companies_ServiceAvailable_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<Population> __Game_City_Population_RO_ComponentLookup;
			[ReadOnly]
			public BufferLookup<HouseholdCitizen> __Game_Citizens_HouseholdCitizen_RO_BufferLookup;
			[ReadOnly]
			public ComponentLookup<CurrentDistrict> __Game_Areas_CurrentDistrict_RO_ComponentLookup;
			[ReadOnly]
			public BufferLookup<DistrictModifier> __Game_Areas_DistrictModifier_RO_BufferLookup;
			[ReadOnly]
			public ComponentLookup<WorkProvider> __Game_Companies_WorkProvider_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<WorkplaceData> __Game_Prefabs_WorkplaceData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> __Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<ResourceData> __Game_Prefabs_ResourceData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<LeisureState> __Game_Citizens_LeisureState_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<Deleted> __Game_Common_Deleted_RO_ComponentLookup;
			[ReadOnly]
			public BufferLookup<LocationVisitor> __Game_Buildings_LocationVisitor_RO_BufferLookup;
			[ReadOnly]
			public ComponentLookup<VisitLocationData> __Game_Prefabs_VisitLocationData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<VisitLocationPerCellData> __Game_Prefabs_VisitLocationPerCellData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<BuildingData> __Game_Prefabs_BuildingData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> __Game_Prefabs_BuildingPropertyData_RO_ComponentLookup;
			[ReadOnly]
			public BufferLookup<InstalledUpgrade> __Game_Buildings_InstalledUpgrade_RO_BufferLookup;
			[ReadOnly]
			public BufferLookup<RideVisitors> __Game_Buildings_RideVisitors_RO_BufferLookup;
			[ReadOnly]
			public ComponentLookup<AmusementRideData> __Game_Prefabs_AmusementRideData_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<Game.Buildings.AmusementRideBuilding> __Game_Buildings_AmusementRideBuilding_RO_ComponentLookup;
			public BufferLookup<VisitedLeisures> __Game_Citizens_VisitedLeisures_RW_BufferLookup;
			public ComponentLookup<LeisureSearchInfo> __Game_Citizens_LeisureSearchInfo_RW_ComponentLookup;
			public ComponentLookup<LeisureSearchResult> __Game_Citizens_LeisureSearchResult_RW_ComponentLookup;
			public BufferLookup<LeisureCandidate> __Game_Citizens_LeisureCandidate_RW_BufferLookup;
			public BufferLookup<LeisureStayRoll> __Game_Citizens_LeisureStayRoll_RW_BufferLookup;
			[ReadOnly]
			public ComponentLookup<CurrentOverlayDistrict> __Game_Areas_CurrentOverlayDistrict_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<LeisureDistrict> __Game_Areas_LeisureDistrict_RO_ComponentLookup;
			[ReadOnly]
			public BufferLookup<LeisureDistrictProvider> __Game_Areas_LeisureDistrictProvider_RO_BufferLookup;
			[ReadOnly]
			public BufferLookup<Policy> __Game_Policies_Policy_RO_BufferLookup;
			[ReadOnly]
			public ComponentLookup<ParkTierData> __Game_Prefabs_ParkTierData_RO_ComponentLookup;
			public ComponentLookup<ServiceAvailable> __Game_Companies_ServiceAvailable_RW_ComponentLookup;
			public BufferLookup<Game.Economy.Resources> __Game_Economy_Resources_RW_BufferLookup;
			[ReadOnly]
			public ComponentLookup<HouseholdMember> __Game_Citizens_HouseholdMember_RO_ComponentLookup;
			[ReadOnly]
			public ComponentLookup<ServiceCompanyData> __Game_Companies_ServiceCompanyData_RO_ComponentLookup;
		}
	}
}

using System;
using System.Runtime.CompilerServices;
using Colossal.Collections;
using Colossal.Entities;
using Colossal.Mathematics;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Net;
using Game.Notifications;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using Game.Triggers;
using Game.Vehicles;
using Game.Zones;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Entities.Internal;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Scripting;
using Game;
using Game.Simulation;
using BitulaMod.SmallCity;

namespace BitulaMod.Override
{
	// Token: 0x0200167E RID: 5758
	public partial class BuildingUpkeepSystem : GameSystemBase
	{
		// Token: 0x06006DB4 RID: 28084 RVA: 0x003D27F8 File Offset: 0x003D09F8
		public override int GetUpdateInterval(SystemUpdatePhase phase)
		{
			return 262144 / (BuildingUpkeepSystem.kUpdatesPerDay * 16);
		}

		// Token: 0x06006DB5 RID: 28085 RVA: 0x003D2808 File Offset: 0x003D0A08
		public static float GetHeatingMultiplier(float temperature)
		{
			return math.max(0f, 15f - temperature);
		}

		// Token: 0x06006DB6 RID: 28086 RVA: 0x003D281C File Offset: 0x003D0A1C
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_EndFrameBarrier = base.World.GetOrCreateSystemManaged<EndFrameBarrier>();
			this.m_ResourceSystem = base.World.GetOrCreateSystemManaged<ResourceSystem>();
			this.m_ClimateSystem = base.World.GetOrCreateSystemManaged<ClimateSystem>();
			this.m_IconCommandSystem = base.World.GetOrCreateSystemManaged<IconCommandSystem>();
			this.m_TriggerSystem = base.World.GetOrCreateSystemManaged<TriggerSystem>();
			this.m_CitySystem = base.World.GetOrCreateSystemManaged<CitySystem>();
			this.m_ZoneBuiltRequirementSystemSystem = base.World.GetOrCreateSystemManaged<ZoneBuiltRequirementSystem>();
			this.m_ZoneSearchSystem = base.World.GetOrCreateSystemManaged<Game.Zones.SearchSystem>();
			this.m_ElectricityRoadConnectionGraphSystem = base.World.GetOrCreateSystemManaged<ElectricityRoadConnectionGraphSystem>();
			this.m_WaterPipeRoadConnectionGraphSystem = base.World.GetOrCreateSystemManaged<WaterPipeRoadConnectionGraphSystem>();
			this.m_CityProductionStatisticSystem = base.World.GetOrCreateSystemManaged<CityProductionStatisticSystem>();
			this.m_UpkeepExpenseQueue = new NativeQueue<BuildingUpkeepSystem.UpkeepPayment>(Allocator.Persistent);
			this.m_LevelUpMaterialQueue = new NativeQueue<BuildingUpkeepSystem.LevelUpMaterial>(Allocator.Persistent);
			this.m_BuildingSettingsQuery = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadOnly<BuildingConfigurationData>(),
				ComponentType.ReadOnly<ZoneLevelUpResourceData>()
			});
			this.m_LevelupQueue = new NativeQueue<Entity>(Allocator.Persistent);
			this.m_LeveldownQueue = new NativeQueue<Entity>(Allocator.Persistent);
			this.m_BuildingGroup = base.GetEntityQuery(new EntityQueryDesc[]
			{
				new EntityQueryDesc
				{
					All = new ComponentType[]
					{
						ComponentType.ReadOnly<BuildingCondition>(),
						ComponentType.ReadOnly<PrefabRef>(),
						ComponentType.ReadOnly<UpdateFrame>()
					},
					Any = new ComponentType[0],
					None = new ComponentType[]
					{
						ComponentType.ReadOnly<Abandoned>(),
						ComponentType.ReadOnly<Destroyed>(),
						ComponentType.ReadOnly<Deleted>(),
						ComponentType.ReadOnly<Temp>(),
						ComponentType.ReadWrite<ResourceNeeding>()
					}
				}
			});
			this.m_ResourceNeedingBuildingGroup = base.GetEntityQuery(new EntityQueryDesc[]
			{
				new EntityQueryDesc
				{
					All = new ComponentType[]
					{
						ComponentType.ReadWrite<ResourceNeeding>(),
						ComponentType.ReadOnly<BuildingCondition>(),
						ComponentType.ReadOnly<PrefabRef>(),
						ComponentType.ReadOnly<UpdateFrame>()
					},
					Any = new ComponentType[0],
					None = new ComponentType[]
					{
						ComponentType.ReadOnly<Abandoned>(),
						ComponentType.ReadOnly<Destroyed>(),
						ComponentType.ReadOnly<Deleted>(),
						ComponentType.ReadOnly<Temp>()
					}
				}
			});
			this.m_BuildingPrefabGroup = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadOnly<BuildingData>(),
				ComponentType.ReadOnly<BuildingSpawnGroupData>(),
				ComponentType.ReadOnly<PrefabData>()
			});
			this.m_GoodsDeliveryRequestArchetype = base.EntityManager.CreateArchetype(new ComponentType[]
			{
				ComponentType.ReadWrite<ServiceRequest>(),
				ComponentType.ReadWrite<GoodsDeliveryRequest>(),
				ComponentType.ReadWrite<RequestGroup>()
			});
			base.RequireAnyForUpdate(new EntityQuery[] { this.m_BuildingGroup, this.m_ResourceNeedingBuildingGroup });
			base.RequireForUpdate(this.m_BuildingSettingsQuery);
		}

		// Token: 0x06006DB7 RID: 28087 RVA: 0x003D2B4F File Offset: 0x003D0D4F
		[Preserve]
		protected override void OnDestroy()
		{
			base.OnDestroy();
			this.m_UpkeepExpenseQueue.Dispose();
			this.m_LevelUpMaterialQueue.Dispose();
			this.m_LevelupQueue.Dispose();
			this.m_LeveldownQueue.Dispose();
		}

		// Token: 0x06006DB8 RID: 28088 RVA: 0x003D2B84 File Offset: 0x003D0D84
		[Preserve]
		protected override void OnUpdate()
		{
			uint updateFrame = SimulationUtils.GetUpdateFrame(this.m_SimulationSystem.frameIndex, BuildingUpkeepSystem.kUpdatesPerDay, 16);
			this.m_BuildingGroup.SetSharedComponentFilter<UpdateFrame>(new UpdateFrame(updateFrame));
			BuildingConfigurationData singleton = this.m_BuildingSettingsQuery.GetSingleton<BuildingConfigurationData>();
			BuildingUpkeepSystem.BuildingUpkeepJob buildingUpkeepJob = default(BuildingUpkeepSystem.BuildingUpkeepJob);
			buildingUpkeepJob.m_ConditionType = InternalCompilerInterface.GetComponentTypeHandle<BuildingCondition>(ref this.__TypeHandle.__Game_Buildings_BuildingCondition_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			buildingUpkeepJob.m_PrefabType = InternalCompilerInterface.GetComponentTypeHandle<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			buildingUpkeepJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			buildingUpkeepJob.m_RenterType = InternalCompilerInterface.GetBufferTypeHandle<Renter>(ref this.__TypeHandle.__Game_Buildings_Renter_RO_BufferTypeHandle, ref base.CheckedStateRef);
			buildingUpkeepJob.m_Buildings = InternalCompilerInterface.GetComponentLookup<Building>(ref this.__TypeHandle.__Game_Buildings_Building_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_ConsumptionDatas = InternalCompilerInterface.GetComponentLookup<ConsumptionData>(ref this.__TypeHandle.__Game_Prefabs_ConsumptionData_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_Availabilities = InternalCompilerInterface.GetBufferLookup<ResourceAvailability>(ref this.__TypeHandle.__Game_Net_ResourceAvailability_RO_BufferLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_LevelUpResourceDataBufs = InternalCompilerInterface.GetBufferLookup<LevelUpResourceData>(ref this.__TypeHandle.__Game_Prefabs_LevelUpResourceData_RO_BufferLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_ZoneLevelUpResourceDataBufs = InternalCompilerInterface.GetBufferLookup<ZoneLevelUpResourceData>(ref this.__TypeHandle.__Game_Prefabs_ZoneLevelUpResourceData_RO_BufferLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_BuildingPropertyDatas = InternalCompilerInterface.GetComponentLookup<BuildingPropertyData>(ref this.__TypeHandle.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_CityModifierBufs = InternalCompilerInterface.GetBufferLookup<CityModifier>(ref this.__TypeHandle.__Game_City_CityModifier_RO_BufferLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_SignatureDatas = InternalCompilerInterface.GetComponentLookup<SignatureBuildingData>(ref this.__TypeHandle.__Game_Prefabs_SignatureBuildingData_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_Abandoned = InternalCompilerInterface.GetComponentLookup<Abandoned>(ref this.__TypeHandle.__Game_Buildings_Abandoned_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_Destroyed = InternalCompilerInterface.GetComponentLookup<Destroyed>(ref this.__TypeHandle.__Game_Common_Destroyed_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_SpawnableBuildingDatas = InternalCompilerInterface.GetComponentLookup<SpawnableBuildingData>(ref this.__TypeHandle.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_ZoneDatas = InternalCompilerInterface.GetComponentLookup<ZoneData>(ref this.__TypeHandle.__Game_Prefabs_ZoneData_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_Households = InternalCompilerInterface.GetComponentLookup<Household>(ref this.__TypeHandle.__Game_Citizens_Household_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_OwnedVehicles = InternalCompilerInterface.GetBufferLookup<OwnedVehicle>(ref this.__TypeHandle.__Game_Vehicles_OwnedVehicle_RO_BufferLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_LayoutElements = InternalCompilerInterface.GetBufferLookup<LayoutElement>(ref this.__TypeHandle.__Game_Vehicles_LayoutElement_RO_BufferLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_DeliveryTrucks = InternalCompilerInterface.GetComponentLookup<Game.Vehicles.DeliveryTruck>(ref this.__TypeHandle.__Game_Vehicles_DeliveryTruck_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_PrefabRefs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_IndustrialProcessDatas = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_ServiceAvailables = InternalCompilerInterface.GetComponentLookup<ServiceAvailable>(ref this.__TypeHandle.__Game_Companies_ServiceAvailable_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_City = this.m_CitySystem.City;
			buildingUpkeepJob.m_ResourcePrefabs = this.m_ResourceSystem.GetPrefabs();
			buildingUpkeepJob.m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_Resources = InternalCompilerInterface.GetBufferLookup<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RO_BufferLookup, ref base.CheckedStateRef);
			buildingUpkeepJob.m_BuildingConfigurationData = singleton;
			buildingUpkeepJob.m_BuildingConfigLevelResourceBuf = this.m_BuildingSettingsQuery.GetSingletonBuffer<ZoneLevelUpResourceData>(true);
			buildingUpkeepJob.m_TemperatureUpkeep = BuildingUpkeepSystem.GetHeatingMultiplier(this.m_ClimateSystem.temperature);
			buildingUpkeepJob.m_DebugFastLeveling = this.debugFastLeveling;
			buildingUpkeepJob.m_GoodsDeliveryRequestArchetype = this.m_GoodsDeliveryRequestArchetype;
			buildingUpkeepJob.m_UpkeepExpenseQueue = this.m_UpkeepExpenseQueue.AsParallelWriter();
			buildingUpkeepJob.m_LevelDownQueue = this.m_LeveldownQueue.AsParallelWriter();
			buildingUpkeepJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter();
			buildingUpkeepJob.m_IconCommandBuffer = this.m_IconCommandSystem.CreateCommandBuffer();
            buildingUpkeepJob.m_SmallCityBuilding = SmallCity<SCBuilding>.Create(ref base.CheckedStateRef);
            BuildingUpkeepSystem.BuildingUpkeepJob buildingUpkeepJob2 = buildingUpkeepJob;
            base.Dependency = buildingUpkeepJob2.ScheduleParallel(this.m_BuildingGroup, base.Dependency);
            SmallCity<SCBuilding>.AddProducer(ref base.CheckedStateRef, base.Dependency);
            this.m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
			this.m_IconCommandSystem.AddCommandBufferWriter(base.Dependency);
			this.m_ResourceSystem.AddPrefabsReader(base.Dependency);
			BuildingUpkeepSystem.ResourceNeedingUpkeepJob resourceNeedingUpkeepJob = default(BuildingUpkeepSystem.ResourceNeedingUpkeepJob);
			resourceNeedingUpkeepJob.m_ConditionType = InternalCompilerInterface.GetComponentTypeHandle<BuildingCondition>(ref this.__TypeHandle.__Game_Buildings_BuildingCondition_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			resourceNeedingUpkeepJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			resourceNeedingUpkeepJob.m_ResourceNeedingType = InternalCompilerInterface.GetBufferTypeHandle<ResourceNeeding>(ref this.__TypeHandle.__Game_Buildings_ResourceNeeding_RW_BufferTypeHandle, ref base.CheckedStateRef);
			resourceNeedingUpkeepJob.m_GuestVehicleBufs = InternalCompilerInterface.GetBufferLookup<GuestVehicle>(ref this.__TypeHandle.__Game_Vehicles_GuestVehicle_RO_BufferLookup, ref base.CheckedStateRef);
			resourceNeedingUpkeepJob.m_BuildingConfigurationData = singleton;
			resourceNeedingUpkeepJob.m_LeveUpMaterialQueue = this.m_LevelUpMaterialQueue.AsParallelWriter();
			resourceNeedingUpkeepJob.m_LevelupQueue = this.m_LevelupQueue.AsParallelWriter();
			resourceNeedingUpkeepJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter();
			resourceNeedingUpkeepJob.m_IconCommandBuffer = this.m_IconCommandSystem.CreateCommandBuffer();
			BuildingUpkeepSystem.ResourceNeedingUpkeepJob resourceNeedingUpkeepJob2 = resourceNeedingUpkeepJob;
			base.Dependency = resourceNeedingUpkeepJob2.ScheduleParallel(this.m_ResourceNeedingBuildingGroup, base.Dependency);
			this.m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
			BuildingUpkeepSystem.LevelupJob levelupJob = default(BuildingUpkeepSystem.LevelupJob);
			levelupJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			levelupJob.m_SpawnableBuildingType = InternalCompilerInterface.GetComponentTypeHandle<SpawnableBuildingData>(ref this.__TypeHandle.__Game_Prefabs_SpawnableBuildingData_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			levelupJob.m_BuildingType = InternalCompilerInterface.GetComponentTypeHandle<BuildingData>(ref this.__TypeHandle.__Game_Prefabs_BuildingData_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			levelupJob.m_BuildingPropertyType = InternalCompilerInterface.GetComponentTypeHandle<BuildingPropertyData>(ref this.__TypeHandle.__Game_Prefabs_BuildingPropertyData_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			levelupJob.m_ObjectGeometryType = InternalCompilerInterface.GetComponentTypeHandle<ObjectGeometryData>(ref this.__TypeHandle.__Game_Prefabs_ObjectGeometryData_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			levelupJob.m_BuildingSpawnGroupType = InternalCompilerInterface.GetSharedComponentTypeHandle<BuildingSpawnGroupData>(ref this.__TypeHandle.__Game_Prefabs_BuildingSpawnGroupData_SharedComponentTypeHandle, ref base.CheckedStateRef);
			levelupJob.m_TransformData = InternalCompilerInterface.GetComponentLookup<Transform>(ref this.__TypeHandle.__Game_Objects_Transform_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_BlockData = InternalCompilerInterface.GetComponentLookup<Block>(ref this.__TypeHandle.__Game_Zones_Block_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_ValidAreaData = InternalCompilerInterface.GetComponentLookup<ValidArea>(ref this.__TypeHandle.__Game_Zones_ValidArea_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_PrefabDatas = InternalCompilerInterface.GetComponentLookup<PrefabData>(ref this.__TypeHandle.__Game_Prefabs_PrefabData_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_SpawnableBuildings = InternalCompilerInterface.GetComponentLookup<SpawnableBuildingData>(ref this.__TypeHandle.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_Buildings = InternalCompilerInterface.GetComponentLookup<BuildingData>(ref this.__TypeHandle.__Game_Prefabs_BuildingData_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_BuildingPropertyDatas = InternalCompilerInterface.GetComponentLookup<BuildingPropertyData>(ref this.__TypeHandle.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_OfficeBuilding = InternalCompilerInterface.GetComponentLookup<OfficeBuilding>(ref this.__TypeHandle.__Game_Prefabs_OfficeBuilding_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_ZoneData = InternalCompilerInterface.GetComponentLookup<ZoneData>(ref this.__TypeHandle.__Game_Prefabs_ZoneData_RO_ComponentLookup, ref base.CheckedStateRef);
			levelupJob.m_Cells = InternalCompilerInterface.GetBufferLookup<Cell>(ref this.__TypeHandle.__Game_Zones_Cell_RO_BufferLookup, ref base.CheckedStateRef);
			levelupJob.m_BuildingConfigurationData = singleton;
			JobHandle jobHandle;
			levelupJob.m_SpawnableBuildingChunks = this.m_BuildingPrefabGroup.ToArchetypeChunkListAsync(base.World.UpdateAllocator.ToAllocator, out jobHandle);
			JobHandle jobHandle2;
			levelupJob.m_ZoneSearchTree = this.m_ZoneSearchSystem.GetSearchTree(true, out jobHandle2);
			levelupJob.m_RandomSeed = RandomSeed.Next();
			levelupJob.m_IconCommandBuffer = this.m_IconCommandSystem.CreateCommandBuffer();
			levelupJob.m_LevelupQueue = this.m_LevelupQueue;
			levelupJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer();
			levelupJob.m_TriggerBuffer = this.m_TriggerSystem.CreateActionBuffer();
			JobHandle jobHandle3;
			levelupJob.m_ZoneBuiltLevelQueue = this.m_ZoneBuiltRequirementSystemSystem.GetZoneBuiltLevelQueue(out jobHandle3);
			BuildingUpkeepSystem.LevelupJob levelupJob2 = levelupJob;
			base.Dependency = levelupJob2.Schedule(JobUtils.CombineDependencies(base.Dependency, jobHandle, jobHandle2, jobHandle3));
			this.m_ZoneSearchSystem.AddSearchTreeReader(base.Dependency);
			this.m_ZoneBuiltRequirementSystemSystem.AddWriter(base.Dependency);
			this.m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
			this.m_TriggerSystem.AddActionBufferWriter(base.Dependency);
			BuildingUpkeepSystem.LeveldownJob leveldownJob = default(BuildingUpkeepSystem.LeveldownJob);
			leveldownJob.m_BuildingDatas = InternalCompilerInterface.GetComponentLookup<BuildingData>(ref this.__TypeHandle.__Game_Prefabs_BuildingData_RO_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_SpawnableBuildings = InternalCompilerInterface.GetComponentLookup<SpawnableBuildingData>(ref this.__TypeHandle.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_Buildings = InternalCompilerInterface.GetComponentLookup<Building>(ref this.__TypeHandle.__Game_Buildings_Building_RW_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_ElectricityConsumers = InternalCompilerInterface.GetComponentLookup<ElectricityConsumer>(ref this.__TypeHandle.__Game_Buildings_ElectricityConsumer_RO_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_GarbageProducers = InternalCompilerInterface.GetComponentLookup<GarbageProducer>(ref this.__TypeHandle.__Game_Buildings_GarbageProducer_RO_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_MailProducers = InternalCompilerInterface.GetComponentLookup<MailProducer>(ref this.__TypeHandle.__Game_Buildings_MailProducer_RO_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_WaterConsumers = InternalCompilerInterface.GetComponentLookup<WaterConsumer>(ref this.__TypeHandle.__Game_Buildings_WaterConsumer_RO_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_BuildingPropertyDatas = InternalCompilerInterface.GetComponentLookup<BuildingPropertyData>(ref this.__TypeHandle.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_OfficeBuilding = InternalCompilerInterface.GetComponentLookup<OfficeBuilding>(ref this.__TypeHandle.__Game_Prefabs_OfficeBuilding_RO_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_TriggerBuffer = this.m_TriggerSystem.CreateActionBuffer();
			leveldownJob.m_CrimeProducers = InternalCompilerInterface.GetComponentLookup<CrimeProducer>(ref this.__TypeHandle.__Game_Buildings_CrimeProducer_RW_ComponentLookup, ref base.CheckedStateRef);
			leveldownJob.m_Renters = InternalCompilerInterface.GetBufferLookup<Renter>(ref this.__TypeHandle.__Game_Buildings_Renter_RW_BufferLookup, ref base.CheckedStateRef);
			leveldownJob.m_BuildingConfigurationData = singleton;
			leveldownJob.m_LeveldownQueue = this.m_LeveldownQueue;
			leveldownJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer();
			JobHandle jobHandle4;
			leveldownJob.m_UpdatedElectricityRoadEdges = this.m_ElectricityRoadConnectionGraphSystem.GetEdgeUpdateQueue(out jobHandle4);
			JobHandle jobHandle5;
			leveldownJob.m_UpdatedWaterPipeRoadEdges = this.m_WaterPipeRoadConnectionGraphSystem.GetEdgeUpdateQueue(out jobHandle5);
			leveldownJob.m_IconCommandBuffer = this.m_IconCommandSystem.CreateCommandBuffer();
			leveldownJob.m_SimulationFrame = this.m_SimulationSystem.frameIndex;
			BuildingUpkeepSystem.LeveldownJob leveldownJob2 = leveldownJob;
			base.Dependency = leveldownJob2.Schedule(JobHandle.CombineDependencies(base.Dependency, jobHandle4, jobHandle5));
			this.m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
			this.m_ElectricityRoadConnectionGraphSystem.AddQueueWriter(base.Dependency);
			this.m_IconCommandSystem.AddCommandBufferWriter(base.Dependency);
			this.m_TriggerSystem.AddActionBufferWriter(base.Dependency);
			BuildingUpkeepSystem.UpkeepPaymentJob upkeepPaymentJob = default(BuildingUpkeepSystem.UpkeepPaymentJob);
			upkeepPaymentJob.m_Resources = InternalCompilerInterface.GetBufferLookup<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferLookup, ref base.CheckedStateRef);
			upkeepPaymentJob.m_Households = InternalCompilerInterface.GetComponentLookup<Household>(ref this.__TypeHandle.__Game_Citizens_Household_RW_ComponentLookup, ref base.CheckedStateRef);
			upkeepPaymentJob.m_UpkeepExpenseQueue = this.m_UpkeepExpenseQueue;
			upkeepPaymentJob.m_LevelUpMaterialQueue = this.m_LevelUpMaterialQueue;
			JobHandle jobHandle6;
			upkeepPaymentJob.m_UpkeepMaterialAccumulator = this.m_CityProductionStatisticSystem.GetCityResourceUsageAccumulator(CityProductionStatisticSystem.CityResourceUsage.Consumer.LevelUp, out jobHandle6);
			BuildingUpkeepSystem.UpkeepPaymentJob upkeepPaymentJob2 = upkeepPaymentJob;
			base.Dependency = upkeepPaymentJob2.Schedule(JobHandle.CombineDependencies(base.Dependency, jobHandle6));
		}

		// Token: 0x06006DB9 RID: 28089 RVA: 0x003D3698 File Offset: 0x003D1898
		public void DebugLevelUp(Entity building, ComponentLookup<BuildingCondition> conditions, ComponentLookup<SpawnableBuildingData> spawnables, ComponentLookup<PrefabRef> prefabRefs, ComponentLookup<ZoneData> zoneDatas, ComponentLookup<BuildingPropertyData> propertyDatas)
		{
			if (conditions.HasComponent(building) && prefabRefs.HasComponent(building))
			{
				Entity prefab = prefabRefs[building].m_Prefab;
				if (spawnables.HasComponent(prefab) && propertyDatas.HasComponent(prefab))
				{
					SpawnableBuildingData spawnableBuildingData = spawnables[prefab];
					if (zoneDatas.HasComponent(spawnableBuildingData.m_ZonePrefab))
					{
						this.m_LevelupQueue.Enqueue(building);
					}
				}
			}
		}

		// Token: 0x06006DBA RID: 28090 RVA: 0x003D3700 File Offset: 0x003D1900
		public void DebugLevelDown(Entity building, ComponentLookup<BuildingCondition> conditions, ComponentLookup<SpawnableBuildingData> spawnables, ComponentLookup<PrefabRef> prefabRefs, ComponentLookup<ZoneData> zoneDatas, ComponentLookup<BuildingPropertyData> propertyDatas)
		{
			if (conditions.HasComponent(building) && prefabRefs.HasComponent(building))
			{
				BuildingCondition buildingCondition = conditions[building];
				Entity prefab = prefabRefs[building].m_Prefab;
				if (spawnables.HasComponent(prefab) && propertyDatas.HasComponent(prefab))
				{
					SpawnableBuildingData spawnableBuildingData = spawnables[prefab];
					if (zoneDatas.HasComponent(spawnableBuildingData.m_ZonePrefab))
					{
						AreaType areaType = zoneDatas[spawnableBuildingData.m_ZonePrefab].m_AreaType;
						int levelingCost = BuildingUtils.GetLevelingCost(areaType, propertyDatas[prefab], (int)spawnableBuildingData.m_Level, base.EntityManager.GetBuffer<CityModifier>(this.m_CitySystem.City, true));
						int abandonCost = BuildingUtils.GetAbandonCost(areaType, propertyDatas[prefab], (int)spawnableBuildingData.m_Level, levelingCost, base.EntityManager.GetBuffer<CityModifier>(this.m_CitySystem.City, true));
						buildingCondition.m_Condition = -3 * abandonCost / 2;
						conditions[building] = buildingCondition;
						this.m_LeveldownQueue.Enqueue(building);
					}
				}
			}
		}

		// Token: 0x06006DBB RID: 28091 RVA: 0x003D380C File Offset: 0x003D1A0C
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			entityQueryBuilder.Dispose();
		}

		// Token: 0x06006DBC RID: 28092 RVA: 0x003D382D File Offset: 0x003D1A2D
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x06006DBD RID: 28093 RVA: 0x00006FBB File Offset: 0x000051BB
		[Preserve]
		public BuildingUpkeepSystem()
		{
		}

		// Token: 0x0400A825 RID: 43045
		public static readonly int kUpdatesPerDay = 16;

		// Token: 0x0400A826 RID: 43046
		public static readonly int kMaterialUpkeep = 4;

		// Token: 0x0400A827 RID: 43047
		private SimulationSystem m_SimulationSystem;

		// Token: 0x0400A828 RID: 43048
		private EndFrameBarrier m_EndFrameBarrier;

		// Token: 0x0400A829 RID: 43049
		private ResourceSystem m_ResourceSystem;

		// Token: 0x0400A82A RID: 43050
		private ClimateSystem m_ClimateSystem;

		// Token: 0x0400A82B RID: 43051
		private CitySystem m_CitySystem;

		// Token: 0x0400A82C RID: 43052
		private IconCommandSystem m_IconCommandSystem;

		// Token: 0x0400A82D RID: 43053
		private TriggerSystem m_TriggerSystem;

		// Token: 0x0400A82E RID: 43054
		private ZoneBuiltRequirementSystem m_ZoneBuiltRequirementSystemSystem;

		// Token: 0x0400A82F RID: 43055
		private Game.Zones.SearchSystem m_ZoneSearchSystem;

		// Token: 0x0400A830 RID: 43056
		private ElectricityRoadConnectionGraphSystem m_ElectricityRoadConnectionGraphSystem;

		// Token: 0x0400A831 RID: 43057
		private WaterPipeRoadConnectionGraphSystem m_WaterPipeRoadConnectionGraphSystem;

		// Token: 0x0400A832 RID: 43058
		private CityProductionStatisticSystem m_CityProductionStatisticSystem;

		// Token: 0x0400A833 RID: 43059
		private NativeQueue<BuildingUpkeepSystem.UpkeepPayment> m_UpkeepExpenseQueue;

		// Token: 0x0400A834 RID: 43060
		private NativeQueue<BuildingUpkeepSystem.LevelUpMaterial> m_LevelUpMaterialQueue;

		// Token: 0x0400A835 RID: 43061
		private NativeQueue<Entity> m_LevelupQueue;

		// Token: 0x0400A836 RID: 43062
		private NativeQueue<Entity> m_LeveldownQueue;

		// Token: 0x0400A837 RID: 43063
		private EntityQuery m_BuildingPrefabGroup;

		// Token: 0x0400A838 RID: 43064
		private EntityQuery m_BuildingSettingsQuery;

		// Token: 0x0400A839 RID: 43065
		private EntityQuery m_BuildingGroup;

		// Token: 0x0400A83A RID: 43066
		private EntityQuery m_ResourceNeedingBuildingGroup;

		// Token: 0x0400A83B RID: 43067
		private EntityArchetype m_GoodsDeliveryRequestArchetype;

		// Token: 0x0400A83C RID: 43068
		public bool debugFastLeveling;

		// Token: 0x0400A83D RID: 43069
		private BuildingUpkeepSystem.TypeHandle __TypeHandle;

		// Token: 0x0200167F RID: 5759
		private struct UpkeepPayment
		{
			// Token: 0x0400A83E RID: 43070
			public Entity m_RenterEntity;

			// Token: 0x0400A83F RID: 43071
			public int m_Price;
		}

		// Token: 0x02001680 RID: 5760
		private struct LevelUpMaterial
		{
			// Token: 0x0400A840 RID: 43072
			public Resource m_Resource;

			// Token: 0x0400A841 RID: 43073
			public int m_Amount;
		}

		// Token: 0x02001681 RID: 5761
		[BurstCompile]
		private struct BuildingUpkeepJob : IJobChunk
		{
            // Token: 0x06006DBF RID: 28095 RVA: 0x003D3864 File Offset: 0x003D1A64
            public SmallCity<SCBuilding> m_SmallCityBuilding;
            private void RequestResourceDelivery(int jobIndex, Entity entity, DynamicBuffer<ResourceNeeding> resourceNeedings, Resource resource, int amount)
			{
				resourceNeedings.Add(new ResourceNeeding
				{
					m_Resource = resource,
					m_Amount = amount,
					m_Flags = ResourceNeedingFlags.Requested
				});
				Entity entity2 = this.m_CommandBuffer.CreateEntity(jobIndex, this.m_GoodsDeliveryRequestArchetype);
				this.m_CommandBuffer.SetComponent<GoodsDeliveryRequest>(jobIndex, entity2, new GoodsDeliveryRequest
				{
					m_ResourceNeeder = entity,
					m_Amount = amount,
					m_Resource = resource
				});
				this.m_CommandBuffer.SetComponent<RequestGroup>(jobIndex, entity2, new RequestGroup(32U));
				this.m_IconCommandBuffer.Add(entity, this.m_BuildingConfigurationData.m_LevelingBuildingNotificationPrefab, IconPriority.Info, IconClusterLayer.Default, (IconFlags)0, default(Entity), false, false, false, 0f);
			}

			// Token: 0x06006DC0 RID: 28096 RVA: 0x003D3920 File Offset: 0x003D1B20
			public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
                m_SmallCityBuilding.SetCommandBuffer(m_CommandBuffer, unfilteredChunkIndex);
                NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				NativeArray<BuildingCondition> nativeArray2 = chunk.GetNativeArray<BuildingCondition>(ref this.m_ConditionType);
				NativeArray<PrefabRef> nativeArray3 = chunk.GetNativeArray<PrefabRef>(ref this.m_PrefabType);
				BufferAccessor<Renter> bufferAccessor = chunk.GetBufferAccessor<Renter>(ref this.m_RenterType);
				int i = 0;
				while (i < chunk.Count)
				{
					Entity entity = nativeArray[i];
					BuildingCondition buildingCondition = nativeArray2[i];
					DynamicBuffer<Renter> dynamicBuffer = bufferAccessor[i];
					Entity prefab = nativeArray3[i].m_Prefab;
                    ConsumptionData ptr = this.m_ConsumptionDatas[prefab];
                    DynamicBuffer<CityModifier> dynamicBuffer2 = this.m_CityModifierBufs[this.m_City];
					SpawnableBuildingData spawnableBuildingData = this.m_SpawnableBuildingDatas[prefab];
					AreaType areaType = this.m_ZoneDatas[spawnableBuildingData.m_ZonePrefab].m_AreaType;
					BuildingPropertyData buildingPropertyData = this.m_BuildingPropertyDatas[prefab];
					int levelingCost = BuildingUtils.GetLevelingCost(areaType, buildingPropertyData, (int)spawnableBuildingData.m_Level, dynamicBuffer2);
					int abandonCost = BuildingUtils.GetAbandonCost(areaType, buildingPropertyData, (int)spawnableBuildingData.m_Level, levelingCost, dynamicBuffer2);
					int num = ptr.m_Upkeep / BuildingUpkeepSystem.kUpdatesPerDay;
					int num2 = num / BuildingUpkeepSystem.kMaterialUpkeep;
					int num3 = num - num2;
					int num4 = 0;
					for (int j = 0; j < dynamicBuffer.Length; j++)
					{
						DynamicBuffer<Resources> dynamicBuffer3;
						if (this.m_Resources.TryGetBuffer(dynamicBuffer[j].m_Renter, out dynamicBuffer3))
						{
							if (this.m_Households.HasComponent(dynamicBuffer[j].m_Renter))
							{
								num4 += EconomyUtils.GetResources(Resource.Money, dynamicBuffer3);
							}
							else
							{
								Entity renter = dynamicBuffer[j].m_Renter;
								bool flag = !this.m_ServiceAvailables.HasComponent(renter);
								IndustrialProcessData industrialProcessData = default(IndustrialProcessData);
								PrefabRef prefabRef;
								if (this.m_PrefabRefs.TryGetComponent(renter, out prefabRef))
								{
									this.m_IndustrialProcessDatas.TryGetComponent(prefabRef.m_Prefab, out industrialProcessData);
								}
								if (this.m_OwnedVehicles.HasBuffer(dynamicBuffer[j].m_Renter))
								{
									num4 += EconomyUtils.GetCompanyTotalWorth(flag, industrialProcessData, dynamicBuffer3, this.m_OwnedVehicles[dynamicBuffer[j].m_Renter], ref this.m_LayoutElements, ref this.m_DeliveryTrucks, this.m_ResourcePrefabs, ref this.m_ResourceDatas);
								}
								else
								{
									num4 += EconomyUtils.GetCompanyTotalWorth(flag, industrialProcessData, dynamicBuffer3, this.m_ResourcePrefabs, ref this.m_ResourceDatas);
								}
							}
						}
					}
					int num5 = 0;
					if (num3 > num4)
					{
						num5 = -this.m_BuildingConfigurationData.m_BuildingConditionDecrement * (int)math.pow(2f, (float)spawnableBuildingData.m_Level) * math.max(1, dynamicBuffer.Length);
					}
					else if (dynamicBuffer.Length > 0)
					{
						num5 = BuildingUtils.GetBuildingConditionChange(areaType, this.m_BuildingConfigurationData) * (int)math.pow(2f, (float)spawnableBuildingData.m_Level) * math.max(1, dynamicBuffer.Length);
						int num6 = num3 / dynamicBuffer.Length;
						for (int k = 0; k < dynamicBuffer.Length; k++)
						{
							this.m_UpkeepExpenseQueue.Enqueue(new BuildingUpkeepSystem.UpkeepPayment
							{
								m_RenterEntity = dynamicBuffer[k].m_Renter,
								m_Price = -num6
							});
						}
					}
					if (this.m_DebugFastLeveling)
					{
						buildingCondition.m_Condition = levelingCost;
					}
					else
					{
						buildingCondition.m_Condition += m_SmallCityBuilding.Get().GetConditionIncrement(num5, dynamicBuffer, buildingPropertyData);
					}
					if (buildingCondition.m_Condition >= levelingCost)
					{
						Building building;
						if (this.m_Buildings.TryGetComponent(entity, out building) && (building.m_Flags & Game.Buildings.BuildingFlags.Historical) != Game.Buildings.BuildingFlags.None)
						{
							buildingCondition.m_Condition = levelingCost;
							nativeArray2[i] = buildingCondition;
						}
						else
						{
							DynamicBuffer<ResourceNeeding> dynamicBuffer4 = this.m_CommandBuffer.AddBuffer<ResourceNeeding>(unfilteredChunkIndex, entity);
							this.m_CommandBuffer.AddBuffer<GuestVehicle>(unfilteredChunkIndex, entity);
							DynamicBuffer<LevelUpResourceData> dynamicBuffer5;
							if (this.m_LevelUpResourceDataBufs.TryGetBuffer(prefab, out dynamicBuffer5) && dynamicBuffer5.Length > 0)
							{
								for (int l = 0; l < dynamicBuffer5.Length; l++)
								{
									this.RequestResourceDelivery(unfilteredChunkIndex, entity, dynamicBuffer4, dynamicBuffer5[l].m_LevelUpResource.m_Resource, dynamicBuffer5[l].m_LevelUpResource.m_Amount);
								}
								goto IL_058E;
							}
							DynamicBuffer<ZoneLevelUpResourceData> dynamicBuffer6;
							if (this.m_ZoneLevelUpResourceDataBufs.TryGetBuffer(spawnableBuildingData.m_ZonePrefab, out dynamicBuffer6) && dynamicBuffer6.Length > 0)
							{
								for (int m = 0; m < dynamicBuffer6.Length; m++)
								{
									if (dynamicBuffer6[m].m_Level == (int)spawnableBuildingData.m_Level)
									{
										this.RequestResourceDelivery(unfilteredChunkIndex, entity, dynamicBuffer4, dynamicBuffer6[m].m_LevelUpResource.m_Resource, dynamicBuffer6[m].m_LevelUpResource.m_Amount);
									}
								}
								goto IL_058E;
							}
							for (int n = 0; n < this.m_BuildingConfigLevelResourceBuf.Length; n++)
							{
								if (this.m_BuildingConfigLevelResourceBuf[n].m_Level == (int)spawnableBuildingData.m_Level)
								{
									this.RequestResourceDelivery(unfilteredChunkIndex, entity, dynamicBuffer4, this.m_BuildingConfigLevelResourceBuf[n].m_LevelUpResource.m_Resource, this.m_BuildingConfigLevelResourceBuf[n].m_LevelUpResource.m_Amount);
								}
							}
							goto IL_058E;
						}
					}
					else
					{
						if (this.m_Abandoned.HasComponent(nativeArray[i]) || this.m_Destroyed.HasComponent(nativeArray[i]) || nativeArray2[i].m_Condition > -abandonCost || this.m_SignatureDatas.HasComponent(prefab))
						{
							goto IL_058E;
						}
						Building building2;
						if (this.m_Buildings.TryGetComponent(entity, out building2) && (building2.m_Flags & Game.Buildings.BuildingFlags.Historical) != Game.Buildings.BuildingFlags.None)
						{
							buildingCondition.m_Condition = -abandonCost;
							goto IL_058E;
						}
						this.m_LevelDownQueue.Enqueue(nativeArray[i]);
						buildingCondition.m_Condition += levelingCost;
						goto IL_058E;
					}
					IL_0599:
					i++;
					continue;
					IL_058E:
					nativeArray2[i] = buildingCondition;
					goto IL_0599;
				}
			}

			// Token: 0x06006DC1 RID: 28097 RVA: 0x003D3ED9 File Offset: 0x003D20D9
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400A842 RID: 43074
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400A843 RID: 43075
			public ComponentTypeHandle<BuildingCondition> m_ConditionType;

			// Token: 0x0400A844 RID: 43076
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> m_PrefabType;

			// Token: 0x0400A845 RID: 43077
			[ReadOnly]
			public BufferTypeHandle<Renter> m_RenterType;

			// Token: 0x0400A846 RID: 43078
			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> m_SpawnableBuildingDatas;

			// Token: 0x0400A847 RID: 43079
			[ReadOnly]
			public BufferLookup<LevelUpResourceData> m_LevelUpResourceDataBufs;

			// Token: 0x0400A848 RID: 43080
			[ReadOnly]
			public BufferLookup<ZoneLevelUpResourceData> m_ZoneLevelUpResourceDataBufs;

			// Token: 0x0400A849 RID: 43081
			[ReadOnly]
			public ComponentLookup<ZoneData> m_ZoneDatas;

			// Token: 0x0400A84A RID: 43082
			[ReadOnly]
			public BufferLookup<Resources> m_Resources;

			// Token: 0x0400A84B RID: 43083
			[ReadOnly]
			public ResourcePrefabs m_ResourcePrefabs;

			// Token: 0x0400A84C RID: 43084
			[ReadOnly]
			public ComponentLookup<ResourceData> m_ResourceDatas;

			// Token: 0x0400A84D RID: 43085
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> m_BuildingPropertyDatas;

			// Token: 0x0400A84E RID: 43086
			[ReadOnly]
			public BufferLookup<CityModifier> m_CityModifierBufs;

			// Token: 0x0400A84F RID: 43087
			[ReadOnly]
			public ComponentLookup<Building> m_Buildings;

			// Token: 0x0400A850 RID: 43088
			[ReadOnly]
			public ComponentLookup<Abandoned> m_Abandoned;

			// Token: 0x0400A851 RID: 43089
			[ReadOnly]
			public ComponentLookup<Destroyed> m_Destroyed;

			// Token: 0x0400A852 RID: 43090
			[ReadOnly]
			public ComponentLookup<SignatureBuildingData> m_SignatureDatas;

			// Token: 0x0400A853 RID: 43091
			[ReadOnly]
			public ComponentLookup<Household> m_Households;

			// Token: 0x0400A854 RID: 43092
			[ReadOnly]
			public BufferLookup<OwnedVehicle> m_OwnedVehicles;

			// Token: 0x0400A855 RID: 43093
			[ReadOnly]
			public BufferLookup<LayoutElement> m_LayoutElements;

			// Token: 0x0400A856 RID: 43094
			[ReadOnly]
			public ComponentLookup<Game.Vehicles.DeliveryTruck> m_DeliveryTrucks;

			// Token: 0x0400A857 RID: 43095
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_PrefabRefs;

			// Token: 0x0400A858 RID: 43096
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> m_IndustrialProcessDatas;

			// Token: 0x0400A859 RID: 43097
			[ReadOnly]
			public ComponentLookup<ServiceAvailable> m_ServiceAvailables;

			// Token: 0x0400A85A RID: 43098
			[ReadOnly]
			public BuildingConfigurationData m_BuildingConfigurationData;

			// Token: 0x0400A85B RID: 43099
			[ReadOnly]
			public DynamicBuffer<ZoneLevelUpResourceData> m_BuildingConfigLevelResourceBuf;

			// Token: 0x0400A85C RID: 43100
			[ReadOnly]
			public ComponentLookup<ConsumptionData> m_ConsumptionDatas;

			// Token: 0x0400A85D RID: 43101
			[ReadOnly]
			public BufferLookup<ResourceAvailability> m_Availabilities;

			// Token: 0x0400A85E RID: 43102
			[ReadOnly]
			public Entity m_City;

			// Token: 0x0400A85F RID: 43103
			[ReadOnly]
			public EntityArchetype m_GoodsDeliveryRequestArchetype;

			// Token: 0x0400A860 RID: 43104
			public float m_TemperatureUpkeep;

			// Token: 0x0400A861 RID: 43105
			public bool m_DebugFastLeveling;

			// Token: 0x0400A862 RID: 43106
			public NativeQueue<BuildingUpkeepSystem.UpkeepPayment>.ParallelWriter m_UpkeepExpenseQueue;

			// Token: 0x0400A863 RID: 43107
			public NativeQueue<Entity>.ParallelWriter m_LevelDownQueue;

			// Token: 0x0400A864 RID: 43108
			public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

			// Token: 0x0400A865 RID: 43109
			public IconCommandBuffer m_IconCommandBuffer;
		}

		// Token: 0x02001682 RID: 5762
		[BurstCompile]
		private struct ResourceNeedingUpkeepJob : IJobChunk
		{
			// Token: 0x06006DC2 RID: 28098 RVA: 0x003D3EE8 File Offset: 0x003D20E8
			public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				BufferAccessor<ResourceNeeding> bufferAccessor = chunk.GetBufferAccessor<ResourceNeeding>(ref this.m_ResourceNeedingType);
				NativeArray<BuildingCondition> nativeArray2 = chunk.GetNativeArray<BuildingCondition>(ref this.m_ConditionType);
				for (int i = 0; i < chunk.Count; i++)
				{
					Entity entity = nativeArray[i];
					if (this.m_GuestVehicleBufs.HasBuffer(entity))
					{
						DynamicBuffer<ResourceNeeding> dynamicBuffer = bufferAccessor[i];
						bool flag = true;
						for (int j = 0; j < dynamicBuffer.Length; j++)
						{
							if (dynamicBuffer[j].m_Flags != ResourceNeedingFlags.Delivered)
							{
								flag = false;
							}
						}
						if (flag)
						{
							for (int k = 0; k < dynamicBuffer.Length; k++)
							{
								this.m_LeveUpMaterialQueue.Enqueue(new BuildingUpkeepSystem.LevelUpMaterial
								{
									m_Resource = dynamicBuffer[k].m_Resource,
									m_Amount = dynamicBuffer[k].m_Amount
								});
							}
							this.m_CommandBuffer.RemoveComponent<ResourceNeeding>(unfilteredChunkIndex, entity);
							this.m_IconCommandBuffer.Remove(entity, this.m_BuildingConfigurationData.m_LevelingBuildingNotificationPrefab, default(Entity), (IconFlags)0);
							this.m_LevelupQueue.Enqueue(entity);
							BuildingCondition buildingCondition = nativeArray2[i];
							buildingCondition.m_Condition = 0;
							nativeArray2[i] = buildingCondition;
						}
					}
				}
			}

			// Token: 0x06006DC3 RID: 28099 RVA: 0x003D403C File Offset: 0x003D223C
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400A866 RID: 43110
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400A867 RID: 43111
			public ComponentTypeHandle<BuildingCondition> m_ConditionType;

			// Token: 0x0400A868 RID: 43112
			public BufferTypeHandle<ResourceNeeding> m_ResourceNeedingType;

			// Token: 0x0400A869 RID: 43113
			[ReadOnly]
			public BufferLookup<GuestVehicle> m_GuestVehicleBufs;

			// Token: 0x0400A86A RID: 43114
			[ReadOnly]
			public BuildingConfigurationData m_BuildingConfigurationData;

			// Token: 0x0400A86B RID: 43115
			public NativeQueue<Entity>.ParallelWriter m_LevelupQueue;

			// Token: 0x0400A86C RID: 43116
			public NativeQueue<BuildingUpkeepSystem.LevelUpMaterial>.ParallelWriter m_LeveUpMaterialQueue;

			// Token: 0x0400A86D RID: 43117
			public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

			// Token: 0x0400A86E RID: 43118
			public IconCommandBuffer m_IconCommandBuffer;
		}

		// Token: 0x02001683 RID: 5763
		[BurstCompile]
		private struct UpkeepPaymentJob : IJob
		{
			// Token: 0x06006DC4 RID: 28100 RVA: 0x003D404C File Offset: 0x003D224C
			public void Execute()
			{
				BuildingUpkeepSystem.UpkeepPayment upkeepPayment;
				while (this.m_UpkeepExpenseQueue.TryDequeue(out upkeepPayment))
				{
					if (this.m_Resources.HasBuffer(upkeepPayment.m_RenterEntity))
					{
						EconomyUtils.AddResources(Resource.Money, upkeepPayment.m_Price, this.m_Resources[upkeepPayment.m_RenterEntity]);
						if (this.m_Households.HasComponent(upkeepPayment.m_RenterEntity))
						{
							Household household = this.m_Households[upkeepPayment.m_RenterEntity];
							household.m_MoneySpendOnBuildingLevelingLastDay += upkeepPayment.m_Price;
							this.m_Households[upkeepPayment.m_RenterEntity] = household;
						}
					}
				}
				BuildingUpkeepSystem.LevelUpMaterial levelUpMaterial;
				while (this.m_LevelUpMaterialQueue.TryDequeue(out levelUpMaterial))
				{
					ref NativeArray<int> ptr = ref this.m_UpkeepMaterialAccumulator;
					int resourceIndex = EconomyUtils.GetResourceIndex(levelUpMaterial.m_Resource);
					ptr[resourceIndex] += levelUpMaterial.m_Amount;
				}
			}

			// Token: 0x0400A86F RID: 43119

			// Token: 0x0400A870 RID: 43120
			public BufferLookup<Resources> m_Resources;

			// Token: 0x0400A871 RID: 43121
			public ComponentLookup<Household> m_Households;

			// Token: 0x0400A872 RID: 43122
			public NativeQueue<BuildingUpkeepSystem.UpkeepPayment> m_UpkeepExpenseQueue;

			// Token: 0x0400A873 RID: 43123
			public NativeQueue<BuildingUpkeepSystem.LevelUpMaterial> m_LevelUpMaterialQueue;

			// Token: 0x0400A874 RID: 43124
			public NativeArray<int> m_UpkeepMaterialAccumulator;
		}

		// Token: 0x02001684 RID: 5764
		[BurstCompile]
		private struct LeveldownJob : IJob
		{
			// Token: 0x06006DC5 RID: 28101 RVA: 0x003D4124 File Offset: 0x003D2324
			public void Execute()
			{
				Entity entity;
				while (this.m_LeveldownQueue.TryDequeue(out entity))
				{
					if (this.m_Prefabs.HasComponent(entity))
					{
						Entity prefab = this.m_Prefabs[entity].m_Prefab;
						if (this.m_SpawnableBuildings.HasComponent(prefab))
						{
							SpawnableBuildingData spawnableBuildingData = this.m_SpawnableBuildings[prefab];
							BuildingData buildingData = this.m_BuildingDatas[prefab];
							BuildingPropertyData buildingPropertyData = this.m_BuildingPropertyDatas[prefab];
							this.m_CommandBuffer.AddComponent<Abandoned>(entity, new Abandoned
							{
								m_AbandonmentTime = this.m_SimulationFrame
							});
							this.m_CommandBuffer.AddComponent<Updated>(entity, default(Updated));
							if (this.m_ElectricityConsumers.HasComponent(entity))
							{
								this.m_CommandBuffer.RemoveComponent<ElectricityConsumer>(entity);
								Entity roadEdge = this.m_Buildings[entity].m_RoadEdge;
								if (roadEdge != Entity.Null)
								{
									this.m_UpdatedElectricityRoadEdges.Enqueue(roadEdge);
								}
							}
							if (this.m_WaterConsumers.HasComponent(entity))
							{
								this.m_CommandBuffer.RemoveComponent<WaterConsumer>(entity);
								Entity roadEdge2 = this.m_Buildings[entity].m_RoadEdge;
								if (roadEdge2 != Entity.Null)
								{
									this.m_UpdatedWaterPipeRoadEdges.Enqueue(roadEdge2);
								}
							}
							if (this.m_GarbageProducers.HasComponent(entity))
							{
								this.m_CommandBuffer.RemoveComponent<GarbageProducer>(entity);
							}
							if (this.m_MailProducers.HasComponent(entity))
							{
								this.m_CommandBuffer.RemoveComponent<MailProducer>(entity);
							}
							if (this.m_CrimeProducers.HasComponent(entity))
							{
								CrimeProducer crimeProducer = this.m_CrimeProducers[entity];
								this.m_CommandBuffer.SetComponent<CrimeProducer>(entity, new CrimeProducer
								{
									m_Crime = crimeProducer.m_Crime * 2f,
									m_PatrolRequest = crimeProducer.m_PatrolRequest
								});
							}
							if (this.m_Renters.HasBuffer(entity))
							{
								DynamicBuffer<Renter> dynamicBuffer = this.m_Renters[entity];
								for (int i = dynamicBuffer.Length - 1; i >= 0; i--)
								{
									this.m_CommandBuffer.RemoveComponent<PropertyRenter>(dynamicBuffer[i].m_Renter);
									dynamicBuffer.RemoveAt(i);
								}
							}
							if ((this.m_Buildings[entity].m_Flags & Game.Buildings.BuildingFlags.HighRentWarning) != Game.Buildings.BuildingFlags.None)
							{
								Building building = this.m_Buildings[entity];
								this.m_IconCommandBuffer.Remove(entity, this.m_BuildingConfigurationData.m_HighRentNotification, default(Entity), (IconFlags)0);
								building.m_Flags &= ~Game.Buildings.BuildingFlags.HighRentWarning;
								this.m_Buildings[entity] = building;
							}
							this.m_IconCommandBuffer.Remove(entity, IconPriority.Problem);
							this.m_IconCommandBuffer.Remove(entity, IconPriority.FatalProblem);
							this.m_IconCommandBuffer.Add(entity, this.m_BuildingConfigurationData.m_AbandonedNotification, IconPriority.FatalProblem, IconClusterLayer.Default, (IconFlags)0, default(Entity), false, false, false, 0f);
							if (buildingPropertyData.CountProperties(AreaType.Commercial) > 0)
							{
								this.m_TriggerBuffer.Enqueue(new TriggerAction(TriggerType.LevelDownCommercialBuilding, Entity.Null, entity, entity, 0f));
							}
							if (buildingPropertyData.CountProperties(AreaType.Industrial) > 0)
							{
								if (this.m_OfficeBuilding.HasComponent(prefab))
								{
									this.m_TriggerBuffer.Enqueue(new TriggerAction(TriggerType.LevelDownOfficeBuilding, Entity.Null, entity, entity, 0f));
								}
								else
								{
									this.m_TriggerBuffer.Enqueue(new TriggerAction(TriggerType.LevelDownIndustrialBuilding, Entity.Null, entity, entity, 0f));
								}
							}
						}
					}
				}
			}

			// Token: 0x0400A875 RID: 43125
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_Prefabs;

			// Token: 0x0400A876 RID: 43126
			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> m_SpawnableBuildings;

			// Token: 0x0400A877 RID: 43127
			[ReadOnly]
			public ComponentLookup<BuildingData> m_BuildingDatas;

			// Token: 0x0400A878 RID: 43128
			public ComponentLookup<Building> m_Buildings;

			// Token: 0x0400A879 RID: 43129
			[ReadOnly]
			public ComponentLookup<ElectricityConsumer> m_ElectricityConsumers;

			// Token: 0x0400A87A RID: 43130
			[ReadOnly]
			public ComponentLookup<WaterConsumer> m_WaterConsumers;

			// Token: 0x0400A87B RID: 43131
			[ReadOnly]
			public ComponentLookup<GarbageProducer> m_GarbageProducers;

			// Token: 0x0400A87C RID: 43132
			[ReadOnly]
			public ComponentLookup<MailProducer> m_MailProducers;

			// Token: 0x0400A87D RID: 43133
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> m_BuildingPropertyDatas;

			// Token: 0x0400A87E RID: 43134
			[ReadOnly]
			public ComponentLookup<OfficeBuilding> m_OfficeBuilding;

			// Token: 0x0400A87F RID: 43135
			public NativeQueue<TriggerAction> m_TriggerBuffer;

			// Token: 0x0400A880 RID: 43136
			public ComponentLookup<CrimeProducer> m_CrimeProducers;

			// Token: 0x0400A881 RID: 43137
			public BufferLookup<Renter> m_Renters;

			// Token: 0x0400A882 RID: 43138
			[ReadOnly]
			public BuildingConfigurationData m_BuildingConfigurationData;

			// Token: 0x0400A883 RID: 43139
			public NativeQueue<Entity> m_LeveldownQueue;

			// Token: 0x0400A884 RID: 43140
			public EntityCommandBuffer m_CommandBuffer;

			// Token: 0x0400A885 RID: 43141
			public NativeQueue<Entity> m_UpdatedElectricityRoadEdges;

			// Token: 0x0400A886 RID: 43142
			public NativeQueue<Entity> m_UpdatedWaterPipeRoadEdges;

			// Token: 0x0400A887 RID: 43143
			public IconCommandBuffer m_IconCommandBuffer;

			// Token: 0x0400A888 RID: 43144
			public uint m_SimulationFrame;
		}

		// Token: 0x02001685 RID: 5765
		[BurstCompile]
		private struct LevelupJob : IJob
		{
			// Token: 0x06006DC6 RID: 28102 RVA: 0x003D447C File Offset: 0x003D267C
			public void Execute()
			{
				Unity.Mathematics.Random random = this.m_RandomSeed.GetRandom(0);
				Entity entity;
				while (this.m_LevelupQueue.TryDequeue(out entity))
				{
					Entity prefab = this.m_Prefabs[entity].m_Prefab;
					if (this.m_SpawnableBuildings.HasComponent(prefab))
					{
						SpawnableBuildingData spawnableBuildingData = this.m_SpawnableBuildings[prefab];
						if (this.m_PrefabDatas.IsComponentEnabled(spawnableBuildingData.m_ZonePrefab))
						{
							BuildingData buildingData = this.m_Buildings[prefab];
							BuildingPropertyData buildingPropertyData = this.m_BuildingPropertyDatas[prefab];
							ZoneData zoneData = this.m_ZoneData[spawnableBuildingData.m_ZonePrefab];
							float maxHeight = this.GetMaxHeight(entity, buildingData);
							Entity entity2 = this.SelectSpawnableBuilding(zoneData.m_ZoneType, (int)(spawnableBuildingData.m_Level + 1), buildingData.m_LotSize, maxHeight, buildingData.m_Flags & (Game.Prefabs.BuildingFlags.LeftAccess | Game.Prefabs.BuildingFlags.RightAccess), buildingPropertyData, ref random);
							if (entity2 != Entity.Null)
							{
								this.m_CommandBuffer.AddComponent<UnderConstruction>(entity, new UnderConstruction
								{
									m_NewPrefab = entity2,
									m_Progress = byte.MaxValue
								});
								if (buildingPropertyData.CountProperties(AreaType.Residential) > 0)
								{
									this.m_TriggerBuffer.Enqueue(new TriggerAction(TriggerType.LevelUpResidentialBuilding, Entity.Null, entity, entity, 0f));
								}
								if (buildingPropertyData.CountProperties(AreaType.Commercial) > 0)
								{
									this.m_TriggerBuffer.Enqueue(new TriggerAction(TriggerType.LevelUpCommercialBuilding, Entity.Null, entity, entity, 0f));
								}
								if (buildingPropertyData.CountProperties(AreaType.Industrial) > 0)
								{
									if (this.m_OfficeBuilding.HasComponent(prefab))
									{
										this.m_TriggerBuffer.Enqueue(new TriggerAction(TriggerType.LevelUpOfficeBuilding, Entity.Null, entity, entity, 0f));
									}
									else
									{
										this.m_TriggerBuffer.Enqueue(new TriggerAction(TriggerType.LevelUpIndustrialBuilding, Entity.Null, entity, entity, 0f));
									}
								}
								this.m_ZoneBuiltLevelQueue.Enqueue(new ZoneBuiltLevelUpdate
								{
									m_Zone = spawnableBuildingData.m_ZonePrefab,
									m_FromLevel = (int)spawnableBuildingData.m_Level,
									m_ToLevel = (int)(spawnableBuildingData.m_Level + 1),
									m_Squares = buildingData.m_LotSize.x * buildingData.m_LotSize.y
								});
								this.m_IconCommandBuffer.Add(entity, this.m_BuildingConfigurationData.m_LevelUpNotification, IconPriority.Info, IconClusterLayer.Transaction, (IconFlags)0, default(Entity), false, false, false, 0f);
							}
						}
					}
				}
			}

			// Token: 0x06006DC7 RID: 28103 RVA: 0x003D46C4 File Offset: 0x003D28C4
			private Entity SelectSpawnableBuilding(ZoneType zoneType, int level, int2 lotSize, float maxHeight, Game.Prefabs.BuildingFlags accessFlags, BuildingPropertyData buildingPropertyData, ref Unity.Mathematics.Random random)
			{
				int num = 0;
				Entity entity = Entity.Null;
				for (int i = 0; i < this.m_SpawnableBuildingChunks.Length; i++)
				{
					ArchetypeChunk archetypeChunk = this.m_SpawnableBuildingChunks[i];
					if (archetypeChunk.GetSharedComponent<BuildingSpawnGroupData>(this.m_BuildingSpawnGroupType).m_ZoneType.Equals(zoneType))
					{
						NativeArray<Entity> nativeArray = archetypeChunk.GetNativeArray(this.m_EntityType);
						NativeArray<SpawnableBuildingData> nativeArray2 = archetypeChunk.GetNativeArray<SpawnableBuildingData>(ref this.m_SpawnableBuildingType);
						NativeArray<BuildingData> nativeArray3 = archetypeChunk.GetNativeArray<BuildingData>(ref this.m_BuildingType);
						NativeArray<BuildingPropertyData> nativeArray4 = archetypeChunk.GetNativeArray<BuildingPropertyData>(ref this.m_BuildingPropertyType);
						NativeArray<ObjectGeometryData> nativeArray5 = archetypeChunk.GetNativeArray<ObjectGeometryData>(ref this.m_ObjectGeometryType);
						for (int j = 0; j < archetypeChunk.Count; j++)
						{
							SpawnableBuildingData spawnableBuildingData = nativeArray2[j];
							BuildingData buildingData = nativeArray3[j];
							BuildingPropertyData buildingPropertyData2 = nativeArray4[j];
							ObjectGeometryData objectGeometryData = nativeArray5[j];
							if (level == (int)spawnableBuildingData.m_Level && lotSize.Equals(buildingData.m_LotSize) && objectGeometryData.m_Size.y <= maxHeight && (buildingData.m_Flags & (Game.Prefabs.BuildingFlags.LeftAccess | Game.Prefabs.BuildingFlags.RightAccess)) == accessFlags && buildingPropertyData.m_ResidentialProperties <= buildingPropertyData2.m_ResidentialProperties && buildingPropertyData.m_AllowedManufactured == buildingPropertyData2.m_AllowedManufactured && buildingPropertyData.m_AllowedInput == buildingPropertyData2.m_AllowedInput && buildingPropertyData.m_AllowedSold == buildingPropertyData2.m_AllowedSold && buildingPropertyData.m_AllowedStored == buildingPropertyData2.m_AllowedStored)
							{
								int num2 = 100;
								num += num2;
								if (random.NextInt(num) < num2)
								{
									entity = nativeArray[j];
								}
							}
						}
					}
				}
				return entity;
			}

			// Token: 0x06006DC8 RID: 28104 RVA: 0x003D4864 File Offset: 0x003D2A64
			private float GetMaxHeight(Entity building, BuildingData prefabBuildingData)
			{
				Transform transform = this.m_TransformData[building];
				float2 xz = math.rotate(transform.m_Rotation, new float3(8f, 0f, 0f)).xz;
				float2 xz2 = math.rotate(transform.m_Rotation, new float3(0f, 0f, 8f)).xz;
				float2 @float = xz * ((float)prefabBuildingData.m_LotSize.x * 0.5f - 0.5f);
				float2 float2 = xz2 * ((float)prefabBuildingData.m_LotSize.y * 0.5f - 0.5f);
				float2 float3 = math.abs(float2) + math.abs(@float);
				BuildingUpkeepSystem.LevelupJob.Iterator iterator = default(BuildingUpkeepSystem.LevelupJob.Iterator);
				iterator.m_Bounds = new Bounds2(transform.m_Position.xz - float3, transform.m_Position.xz + float3);
				iterator.m_LotSize = prefabBuildingData.m_LotSize;
				iterator.m_StartPosition = transform.m_Position.xz + float2 + @float;
				iterator.m_Right = xz;
				iterator.m_Forward = xz2;
				iterator.m_MaxHeight = int.MaxValue;
				iterator.m_BlockData = this.m_BlockData;
				iterator.m_ValidAreaData = this.m_ValidAreaData;
				iterator.m_Cells = this.m_Cells;
				BuildingUpkeepSystem.LevelupJob.Iterator iterator2 = iterator;
				this.m_ZoneSearchTree.Iterate<BuildingUpkeepSystem.LevelupJob.Iterator>(ref iterator2, 0);
				return (float)iterator2.m_MaxHeight - transform.m_Position.y;
			}

			// Token: 0x0400A889 RID: 43145
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400A88A RID: 43146
			[ReadOnly]
			public ComponentTypeHandle<SpawnableBuildingData> m_SpawnableBuildingType;

			// Token: 0x0400A88B RID: 43147
			[ReadOnly]
			public ComponentTypeHandle<BuildingData> m_BuildingType;

			// Token: 0x0400A88C RID: 43148
			[ReadOnly]
			public ComponentTypeHandle<BuildingPropertyData> m_BuildingPropertyType;

			// Token: 0x0400A88D RID: 43149
			[ReadOnly]
			public ComponentTypeHandle<ObjectGeometryData> m_ObjectGeometryType;

			// Token: 0x0400A88E RID: 43150
			[ReadOnly]
			public SharedComponentTypeHandle<BuildingSpawnGroupData> m_BuildingSpawnGroupType;

			// Token: 0x0400A88F RID: 43151
			[ReadOnly]
			public ComponentLookup<Transform> m_TransformData;

			// Token: 0x0400A890 RID: 43152
			[ReadOnly]
			public ComponentLookup<Block> m_BlockData;

			// Token: 0x0400A891 RID: 43153
			[ReadOnly]
			public ComponentLookup<ValidArea> m_ValidAreaData;

			// Token: 0x0400A892 RID: 43154
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_Prefabs;

			// Token: 0x0400A893 RID: 43155
			[ReadOnly]
			public ComponentLookup<PrefabData> m_PrefabDatas;

			// Token: 0x0400A894 RID: 43156
			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> m_SpawnableBuildings;

			// Token: 0x0400A895 RID: 43157
			[ReadOnly]
			public ComponentLookup<BuildingData> m_Buildings;

			// Token: 0x0400A896 RID: 43158
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> m_BuildingPropertyDatas;

			// Token: 0x0400A897 RID: 43159
			[ReadOnly]
			public ComponentLookup<OfficeBuilding> m_OfficeBuilding;

			// Token: 0x0400A898 RID: 43160
			[ReadOnly]
			public ComponentLookup<ZoneData> m_ZoneData;

			// Token: 0x0400A899 RID: 43161
			[ReadOnly]
			public BufferLookup<Cell> m_Cells;

			// Token: 0x0400A89A RID: 43162
			[ReadOnly]
			public BuildingConfigurationData m_BuildingConfigurationData;

			// Token: 0x0400A89B RID: 43163
			[ReadOnly]
			public NativeList<ArchetypeChunk> m_SpawnableBuildingChunks;

			// Token: 0x0400A89C RID: 43164
			[ReadOnly]
			public NativeQuadTree<Entity, Bounds2> m_ZoneSearchTree;

			// Token: 0x0400A89D RID: 43165
			[ReadOnly]
			public RandomSeed m_RandomSeed;

			// Token: 0x0400A89E RID: 43166
			public IconCommandBuffer m_IconCommandBuffer;

			// Token: 0x0400A89F RID: 43167
			public NativeQueue<Entity> m_LevelupQueue;

			// Token: 0x0400A8A0 RID: 43168
			public EntityCommandBuffer m_CommandBuffer;

			// Token: 0x0400A8A1 RID: 43169
			public NativeQueue<TriggerAction> m_TriggerBuffer;

			// Token: 0x0400A8A2 RID: 43170
			public NativeQueue<ZoneBuiltLevelUpdate> m_ZoneBuiltLevelQueue;

			// Token: 0x02001686 RID: 5766
			private struct Iterator : INativeQuadTreeIterator<Entity, Bounds2>, IUnsafeQuadTreeIterator<Entity, Bounds2>
			{
				// Token: 0x06006DC9 RID: 28105 RVA: 0x003D49F3 File Offset: 0x003D2BF3
				public bool Intersect(Bounds2 bounds)
				{
					return MathUtils.Intersect(bounds, this.m_Bounds);
				}

				// Token: 0x06006DCA RID: 28106 RVA: 0x003D4A04 File Offset: 0x003D2C04
				public void Iterate(Bounds2 bounds, Entity blockEntity)
				{
					if (!MathUtils.Intersect(bounds, this.m_Bounds))
					{
						return;
					}
					ValidArea validArea = this.m_ValidAreaData[blockEntity];
					if (validArea.m_Area.y <= validArea.m_Area.x)
					{
						return;
					}
					Block block = this.m_BlockData[blockEntity];
					DynamicBuffer<Cell> dynamicBuffer = this.m_Cells[blockEntity];
					float2 @float = this.m_StartPosition;
					int2 @int;
					@int.y = 0;
					while (@int.y < this.m_LotSize.y)
					{
						float2 float2 = @float;
						@int.x = 0;
						while (@int.x < this.m_LotSize.x)
						{
							int2 cellIndex = ZoneUtils.GetCellIndex(block, float2);
							if (math.all((cellIndex >= validArea.m_Area.xz) & (cellIndex < validArea.m_Area.yw)))
							{
								int num = cellIndex.y * block.m_Size.x + cellIndex.x;
								Cell cell = dynamicBuffer[num];
								if ((cell.m_State & CellFlags.Visible) != CellFlags.None)
								{
									this.m_MaxHeight = math.min(this.m_MaxHeight, (int)cell.m_Height);
								}
							}
							float2 -= this.m_Right;
							@int.x++;
						}
						@float -= this.m_Forward;
						@int.y++;
					}
				}

				// Token: 0x0400A8A3 RID: 43171
				public Bounds2 m_Bounds;

				// Token: 0x0400A8A4 RID: 43172
				public int2 m_LotSize;

				// Token: 0x0400A8A5 RID: 43173
				public float2 m_StartPosition;

				// Token: 0x0400A8A6 RID: 43174
				public float2 m_Right;

				// Token: 0x0400A8A7 RID: 43175
				public float2 m_Forward;

				// Token: 0x0400A8A8 RID: 43176
				public int m_MaxHeight;

				// Token: 0x0400A8A9 RID: 43177
				public ComponentLookup<Block> m_BlockData;

				// Token: 0x0400A8AA RID: 43178
				public ComponentLookup<ValidArea> m_ValidAreaData;

				// Token: 0x0400A8AB RID: 43179
				public BufferLookup<Cell> m_Cells;
			}
		}

		// Token: 0x02001687 RID: 5767
		private struct TypeHandle
		{
			// Token: 0x06006DCB RID: 28107 RVA: 0x003D4B70 File Offset: 0x003D2D70
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Game_Buildings_BuildingCondition_RW_ComponentTypeHandle = state.GetComponentTypeHandle<BuildingCondition>(false);
				this.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle = state.GetComponentTypeHandle<PrefabRef>(true);
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Buildings_Renter_RO_BufferTypeHandle = state.GetBufferTypeHandle<Renter>(true);
				this.__Game_Buildings_Building_RO_ComponentLookup = state.GetComponentLookup<Building>(true);
				this.__Game_Prefabs_ConsumptionData_RO_ComponentLookup = state.GetComponentLookup<ConsumptionData>(true);
				this.__Game_Net_ResourceAvailability_RO_BufferLookup = state.GetBufferLookup<ResourceAvailability>(true);
				this.__Game_Prefabs_LevelUpResourceData_RO_BufferLookup = state.GetBufferLookup<LevelUpResourceData>(true);
				this.__Game_Prefabs_ZoneLevelUpResourceData_RO_BufferLookup = state.GetBufferLookup<ZoneLevelUpResourceData>(true);
				this.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup = state.GetComponentLookup<BuildingPropertyData>(true);
				this.__Game_City_CityModifier_RO_BufferLookup = state.GetBufferLookup<CityModifier>(true);
				this.__Game_Prefabs_SignatureBuildingData_RO_ComponentLookup = state.GetComponentLookup<SignatureBuildingData>(true);
				this.__Game_Buildings_Abandoned_RO_ComponentLookup = state.GetComponentLookup<Abandoned>(true);
				this.__Game_Common_Destroyed_RO_ComponentLookup = state.GetComponentLookup<Destroyed>(true);
				this.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup = state.GetComponentLookup<SpawnableBuildingData>(true);
				this.__Game_Prefabs_ZoneData_RO_ComponentLookup = state.GetComponentLookup<ZoneData>(true);
				this.__Game_Citizens_Household_RO_ComponentLookup = state.GetComponentLookup<Household>(true);
				this.__Game_Vehicles_OwnedVehicle_RO_BufferLookup = state.GetBufferLookup<OwnedVehicle>(true);
				this.__Game_Vehicles_LayoutElement_RO_BufferLookup = state.GetBufferLookup<LayoutElement>(true);
				this.__Game_Vehicles_DeliveryTruck_RO_ComponentLookup = state.GetComponentLookup<Game.Vehicles.DeliveryTruck>(true);
				this.__Game_Prefabs_PrefabRef_RO_ComponentLookup = state.GetComponentLookup<PrefabRef>(true);
				this.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup = state.GetComponentLookup<IndustrialProcessData>(true);
				this.__Game_Companies_ServiceAvailable_RO_ComponentLookup = state.GetComponentLookup<ServiceAvailable>(true);
				this.__Game_Prefabs_ResourceData_RO_ComponentLookup = state.GetComponentLookup<ResourceData>(true);
				this.__Game_Economy_Resources_RO_BufferLookup = state.GetBufferLookup<Resources>(true);
				this.__Game_Buildings_ResourceNeeding_RW_BufferTypeHandle = state.GetBufferTypeHandle<ResourceNeeding>(false);
				this.__Game_Vehicles_GuestVehicle_RO_BufferLookup = state.GetBufferLookup<GuestVehicle>(true);
				this.__Game_Prefabs_SpawnableBuildingData_RO_ComponentTypeHandle = state.GetComponentTypeHandle<SpawnableBuildingData>(true);
				this.__Game_Prefabs_BuildingData_RO_ComponentTypeHandle = state.GetComponentTypeHandle<BuildingData>(true);
				this.__Game_Prefabs_BuildingPropertyData_RO_ComponentTypeHandle = state.GetComponentTypeHandle<BuildingPropertyData>(true);
				this.__Game_Prefabs_ObjectGeometryData_RO_ComponentTypeHandle = state.GetComponentTypeHandle<ObjectGeometryData>(true);
				this.__Game_Prefabs_BuildingSpawnGroupData_SharedComponentTypeHandle = state.GetSharedComponentTypeHandle<BuildingSpawnGroupData>();
				this.__Game_Objects_Transform_RO_ComponentLookup = state.GetComponentLookup<Transform>(true);
				this.__Game_Zones_Block_RO_ComponentLookup = state.GetComponentLookup<Block>(true);
				this.__Game_Zones_ValidArea_RO_ComponentLookup = state.GetComponentLookup<ValidArea>(true);
				this.__Game_Prefabs_PrefabData_RO_ComponentLookup = state.GetComponentLookup<PrefabData>(true);
				this.__Game_Prefabs_BuildingData_RO_ComponentLookup = state.GetComponentLookup<BuildingData>(true);
				this.__Game_Prefabs_OfficeBuilding_RO_ComponentLookup = state.GetComponentLookup<OfficeBuilding>(true);
				this.__Game_Zones_Cell_RO_BufferLookup = state.GetBufferLookup<Cell>(true);
				this.__Game_Buildings_Building_RW_ComponentLookup = state.GetComponentLookup<Building>(false);
				this.__Game_Buildings_ElectricityConsumer_RO_ComponentLookup = state.GetComponentLookup<ElectricityConsumer>(true);
				this.__Game_Buildings_GarbageProducer_RO_ComponentLookup = state.GetComponentLookup<GarbageProducer>(true);
				this.__Game_Buildings_MailProducer_RO_ComponentLookup = state.GetComponentLookup<MailProducer>(true);
				this.__Game_Buildings_WaterConsumer_RO_ComponentLookup = state.GetComponentLookup<WaterConsumer>(true);
				this.__Game_Buildings_CrimeProducer_RW_ComponentLookup = state.GetComponentLookup<CrimeProducer>(false);
				this.__Game_Buildings_Renter_RW_BufferLookup = state.GetBufferLookup<Renter>(false);
				this.__Game_Economy_Resources_RW_BufferLookup = state.GetBufferLookup<Resources>(false);
				this.__Game_Citizens_Household_RW_ComponentLookup = state.GetComponentLookup<Household>(false);
			}

			// Token: 0x0400A8AC RID: 43180
			public ComponentTypeHandle<BuildingCondition> __Game_Buildings_BuildingCondition_RW_ComponentTypeHandle;

			// Token: 0x0400A8AD RID: 43181
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentTypeHandle;

			// Token: 0x0400A8AE RID: 43182
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			// Token: 0x0400A8AF RID: 43183
			[ReadOnly]
			public BufferTypeHandle<Renter> __Game_Buildings_Renter_RO_BufferTypeHandle;

			// Token: 0x0400A8B0 RID: 43184
			[ReadOnly]
			public ComponentLookup<Building> __Game_Buildings_Building_RO_ComponentLookup;

			// Token: 0x0400A8B1 RID: 43185
			[ReadOnly]
			public ComponentLookup<ConsumptionData> __Game_Prefabs_ConsumptionData_RO_ComponentLookup;

			// Token: 0x0400A8B2 RID: 43186
			[ReadOnly]
			public BufferLookup<ResourceAvailability> __Game_Net_ResourceAvailability_RO_BufferLookup;

			// Token: 0x0400A8B3 RID: 43187
			[ReadOnly]
			public BufferLookup<LevelUpResourceData> __Game_Prefabs_LevelUpResourceData_RO_BufferLookup;

			// Token: 0x0400A8B4 RID: 43188
			[ReadOnly]
			public BufferLookup<ZoneLevelUpResourceData> __Game_Prefabs_ZoneLevelUpResourceData_RO_BufferLookup;

			// Token: 0x0400A8B5 RID: 43189
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> __Game_Prefabs_BuildingPropertyData_RO_ComponentLookup;

			// Token: 0x0400A8B6 RID: 43190
			[ReadOnly]
			public BufferLookup<CityModifier> __Game_City_CityModifier_RO_BufferLookup;

			// Token: 0x0400A8B7 RID: 43191
			[ReadOnly]
			public ComponentLookup<SignatureBuildingData> __Game_Prefabs_SignatureBuildingData_RO_ComponentLookup;

			// Token: 0x0400A8B8 RID: 43192
			[ReadOnly]
			public ComponentLookup<Abandoned> __Game_Buildings_Abandoned_RO_ComponentLookup;

			// Token: 0x0400A8B9 RID: 43193
			[ReadOnly]
			public ComponentLookup<Destroyed> __Game_Common_Destroyed_RO_ComponentLookup;

			// Token: 0x0400A8BA RID: 43194
			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> __Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup;

			// Token: 0x0400A8BB RID: 43195
			[ReadOnly]
			public ComponentLookup<ZoneData> __Game_Prefabs_ZoneData_RO_ComponentLookup;

			// Token: 0x0400A8BC RID: 43196
			[ReadOnly]
			public ComponentLookup<Household> __Game_Citizens_Household_RO_ComponentLookup;

			// Token: 0x0400A8BD RID: 43197
			[ReadOnly]
			public BufferLookup<OwnedVehicle> __Game_Vehicles_OwnedVehicle_RO_BufferLookup;

			// Token: 0x0400A8BE RID: 43198
			[ReadOnly]
			public BufferLookup<LayoutElement> __Game_Vehicles_LayoutElement_RO_BufferLookup;

			// Token: 0x0400A8BF RID: 43199
			[ReadOnly]
			public ComponentLookup<Game.Vehicles.DeliveryTruck> __Game_Vehicles_DeliveryTruck_RO_ComponentLookup;

			// Token: 0x0400A8C0 RID: 43200
			[ReadOnly]
			public ComponentLookup<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentLookup;

			// Token: 0x0400A8C1 RID: 43201
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> __Game_Prefabs_IndustrialProcessData_RO_ComponentLookup;

			// Token: 0x0400A8C2 RID: 43202
			[ReadOnly]
			public ComponentLookup<ServiceAvailable> __Game_Companies_ServiceAvailable_RO_ComponentLookup;

			// Token: 0x0400A8C3 RID: 43203
			[ReadOnly]
			public ComponentLookup<ResourceData> __Game_Prefabs_ResourceData_RO_ComponentLookup;

			// Token: 0x0400A8C4 RID: 43204
			[ReadOnly]
			public BufferLookup<Resources> __Game_Economy_Resources_RO_BufferLookup;

			// Token: 0x0400A8C5 RID: 43205
			public BufferTypeHandle<ResourceNeeding> __Game_Buildings_ResourceNeeding_RW_BufferTypeHandle;

			// Token: 0x0400A8C6 RID: 43206
			[ReadOnly]
			public BufferLookup<GuestVehicle> __Game_Vehicles_GuestVehicle_RO_BufferLookup;

			// Token: 0x0400A8C7 RID: 43207
			[ReadOnly]
			public ComponentTypeHandle<SpawnableBuildingData> __Game_Prefabs_SpawnableBuildingData_RO_ComponentTypeHandle;

			// Token: 0x0400A8C8 RID: 43208
			[ReadOnly]
			public ComponentTypeHandle<BuildingData> __Game_Prefabs_BuildingData_RO_ComponentTypeHandle;

			// Token: 0x0400A8C9 RID: 43209
			[ReadOnly]
			public ComponentTypeHandle<BuildingPropertyData> __Game_Prefabs_BuildingPropertyData_RO_ComponentTypeHandle;

			// Token: 0x0400A8CA RID: 43210
			[ReadOnly]
			public ComponentTypeHandle<ObjectGeometryData> __Game_Prefabs_ObjectGeometryData_RO_ComponentTypeHandle;

			// Token: 0x0400A8CB RID: 43211
			public SharedComponentTypeHandle<BuildingSpawnGroupData> __Game_Prefabs_BuildingSpawnGroupData_SharedComponentTypeHandle;

			// Token: 0x0400A8CC RID: 43212
			[ReadOnly]
			public ComponentLookup<Transform> __Game_Objects_Transform_RO_ComponentLookup;

			// Token: 0x0400A8CD RID: 43213
			[ReadOnly]
			public ComponentLookup<Block> __Game_Zones_Block_RO_ComponentLookup;

			// Token: 0x0400A8CE RID: 43214
			[ReadOnly]
			public ComponentLookup<ValidArea> __Game_Zones_ValidArea_RO_ComponentLookup;

			// Token: 0x0400A8CF RID: 43215
			[ReadOnly]
			public ComponentLookup<PrefabData> __Game_Prefabs_PrefabData_RO_ComponentLookup;

			// Token: 0x0400A8D0 RID: 43216
			[ReadOnly]
			public ComponentLookup<BuildingData> __Game_Prefabs_BuildingData_RO_ComponentLookup;

			// Token: 0x0400A8D1 RID: 43217
			[ReadOnly]
			public ComponentLookup<OfficeBuilding> __Game_Prefabs_OfficeBuilding_RO_ComponentLookup;

			// Token: 0x0400A8D2 RID: 43218
			[ReadOnly]
			public BufferLookup<Cell> __Game_Zones_Cell_RO_BufferLookup;

			// Token: 0x0400A8D3 RID: 43219
			public ComponentLookup<Building> __Game_Buildings_Building_RW_ComponentLookup;

			// Token: 0x0400A8D4 RID: 43220
			[ReadOnly]
			public ComponentLookup<ElectricityConsumer> __Game_Buildings_ElectricityConsumer_RO_ComponentLookup;

			// Token: 0x0400A8D5 RID: 43221
			[ReadOnly]
			public ComponentLookup<GarbageProducer> __Game_Buildings_GarbageProducer_RO_ComponentLookup;

			// Token: 0x0400A8D6 RID: 43222
			[ReadOnly]
			public ComponentLookup<MailProducer> __Game_Buildings_MailProducer_RO_ComponentLookup;

			// Token: 0x0400A8D7 RID: 43223
			[ReadOnly]
			public ComponentLookup<WaterConsumer> __Game_Buildings_WaterConsumer_RO_ComponentLookup;

			// Token: 0x0400A8D8 RID: 43224
			public ComponentLookup<CrimeProducer> __Game_Buildings_CrimeProducer_RW_ComponentLookup;

			// Token: 0x0400A8D9 RID: 43225
			public BufferLookup<Renter> __Game_Buildings_Renter_RW_BufferLookup;

			// Token: 0x0400A8DA RID: 43226
			public BufferLookup<Resources> __Game_Economy_Resources_RW_BufferLookup;

			// Token: 0x0400A8DB RID: 43227
			public ComponentLookup<Household> __Game_Citizens_Household_RW_ComponentLookup;
		}
	}
}

using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Colossal;
using Colossal.Collections;
using Colossal.Entities;
using Colossal.Mathematics;
using Game.Achievements;
using Game.Agents;
using Game.Areas;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Routes;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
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
	// Token: 0x020016C3 RID: 5827
	public partial class ExtractorCompanySystem : GameSystemBase
	{
		// Token: 0x0600721F RID: 29215 RVA: 0x003DB92A File Offset: 0x003D9B2A
		public override int GetUpdateInterval(SystemUpdatePhase phase)
		{
			return 262144 / (EconomyUtils.kCompanyUpdatesPerDay * 16);
		}

		// Token: 0x06007220 RID: 29216 RVA: 0x003DB93C File Offset: 0x003D9B3C
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_EndFrameBarrier = base.World.GetOrCreateSystemManaged<EndFrameBarrier>();
			this.m_TaxSystem = base.World.GetOrCreateSystemManaged<TaxSystem>();
			this.m_ResourceSystem = base.World.GetOrCreateSystemManaged<ResourceSystem>();
			this.m_VehicleCapacitySystem = base.World.GetOrCreateSystemManaged<VehicleCapacitySystem>();
			this.m_ProcessingCompanySystem = base.World.GetOrCreateSystemManaged<ProcessingCompanySystem>();
			this.m_ProductionSpecializationSystem = base.World.GetOrCreateSystemManaged<ProductionSpecializationSystem>();
			this.m_AchievementTriggerSystem = base.World.GetOrCreateSystemManaged<AchievementTriggerSystem>();
			this.m_CitySystem = base.World.GetExistingSystemManaged<CitySystem>();
			this.m_CityProductionStatisticSystem = base.World.GetOrCreateSystemManaged<CityProductionStatisticSystem>();
			this.m_CompanyGroup = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadOnly<CompanyStatisticData>(),
				ComponentType.ReadOnly<Game.Companies.ExtractorCompany>(),
				ComponentType.ReadOnly<PropertyRenter>(),
				ComponentType.ReadWrite<Resources>(),
				ComponentType.ReadOnly<PrefabRef>(),
				ComponentType.ReadOnly<WorkProvider>(),
				ComponentType.ReadOnly<UpdateFrame>(),
				ComponentType.ReadWrite<CompanyData>(),
				ComponentType.ReadWrite<Employee>()
			});
			base.RequireForUpdate(this.m_CompanyGroup);
			base.RequireForUpdate<EconomyParameterData>();
			base.RequireForUpdate<ExtractorParameterData>();
		}

		// Token: 0x06007221 RID: 29217 RVA: 0x003DBA90 File Offset: 0x003D9C90
		public static MapFeature GetRequiredMapFeature(Resource output, Entity lotPrefab, ResourcePrefabs resourcePrefabs, ComponentLookup<ResourceData> resourceDatas, ComponentLookup<ExtractorAreaData> extractorAreaDatas)
		{
			ResourceData resourceData;
			ExtractorAreaData extractorAreaData;
			if (resourceDatas.TryGetComponent(resourcePrefabs[output], out resourceData) && resourceData.m_RequireNaturalResource && extractorAreaDatas.TryGetComponent(lotPrefab, out extractorAreaData) && extractorAreaData.m_RequireNaturalResource)
			{
				return extractorAreaData.m_MapFeature;
			}
			return MapFeature.None;
		}

		// Token: 0x06007222 RID: 29218 RVA: 0x003DBAD4 File Offset: 0x003D9CD4
		public static bool GetBestConcentration(Resource resource, Entity mainBuilding, ref BufferLookup<Game.Areas.SubArea> subAreas, ref BufferLookup<InstalledUpgrade> installedUpgrades, ref ComponentLookup<Extractor> extractors, ref ComponentLookup<Geometry> geometries, ref ComponentLookup<PrefabRef> prefabs, ref ComponentLookup<ExtractorAreaData> extractorDatas, ExtractorParameterData extractorParameters, ResourcePrefabs resourcePrefabs, ref ComponentLookup<ResourceData> resourceDatas, out float concentration, out float size)
		{
			concentration = 0f;
			size = 0f;
			ResourceData resourceData;
			bool flag = resourceDatas.TryGetComponent(resourcePrefabs[resource], out resourceData) && resourceData.m_RequireNaturalResource;
			DynamicBuffer<Game.Areas.SubArea> dynamicBuffer;
			if (subAreas.TryGetBuffer(mainBuilding, out dynamicBuffer))
			{
				ExtractorCompanySystem.GetBestConcentration(dynamicBuffer, ref extractors, ref geometries, ref prefabs, ref extractorDatas, extractorParameters, flag, ref concentration, ref size);
			}
			DynamicBuffer<InstalledUpgrade> dynamicBuffer2;
			if (installedUpgrades.TryGetBuffer(mainBuilding, out dynamicBuffer2))
			{
				for (int i = 0; i < dynamicBuffer2.Length; i++)
				{
					if (subAreas.TryGetBuffer(dynamicBuffer2[i].m_Upgrade, out dynamicBuffer))
					{
						ExtractorCompanySystem.GetBestConcentration(dynamicBuffer, ref extractors, ref geometries, ref prefabs, ref extractorDatas, extractorParameters, flag, ref concentration, ref size);
					}
				}
			}
			concentration = math.min(1f, concentration / math.max(1f, size));
			return concentration > 0f;
		}

		// Token: 0x06007223 RID: 29219 RVA: 0x003DBBA4 File Offset: 0x003D9DA4
		private static void GetBestConcentration(DynamicBuffer<Game.Areas.SubArea> subAreas, ref ComponentLookup<Extractor> extractors, ref ComponentLookup<Geometry> geometries, ref ComponentLookup<PrefabRef> prefabs, ref ComponentLookup<ExtractorAreaData> extractorDatas, ExtractorParameterData extractorParameters, bool requireNaturalResource, ref float concentration, ref float size)
		{
			for (int i = 0; i < subAreas.Length; i++)
			{
				Entity area = subAreas[i].m_Area;
				Extractor extractor;
				Geometry geometry;
				PrefabRef prefabRef;
				ExtractorAreaData extractorAreaData;
				if (extractors.TryGetComponent(area, out extractor) && geometries.TryGetComponent(area, out geometry) && prefabs.TryGetComponent(area, out prefabRef) && extractorDatas.TryGetComponent(prefabRef.m_Prefab, out extractorAreaData))
				{
					if (requireNaturalResource && extractorAreaData.m_RequireNaturalResource)
					{
						float num = ExtractorCompanySystem.GetEffectiveConcentration(extractorParameters, extractorAreaData.m_MapFeature, extractor.m_MaxConcentration);
						num = math.min(1f, num);
						concentration += num * geometry.m_SurfaceArea;
						size += geometry.m_SurfaceArea;
					}
					else
					{
						concentration += geometry.m_SurfaceArea;
						size += geometry.m_SurfaceArea;
					}
				}
			}
		}

		// Token: 0x06007224 RID: 29220 RVA: 0x003DBC7C File Offset: 0x003D9E7C
		public static float GetEffectiveConcentration(ExtractorParameterData extractorParameters, MapFeature feature, float concentration)
		{
			float num;
			switch (feature)
			{
			case MapFeature.FertileLand:
				num = extractorParameters.m_FullFertility;
				goto IL_0050;
			case MapFeature.Oil:
				num = extractorParameters.m_FullOil;
				goto IL_0050;
			case MapFeature.Ore:
				num = extractorParameters.m_FullOre;
				goto IL_0050;
			case MapFeature.Fish:
				num = extractorParameters.m_FullFish;
				goto IL_0050;
			}
			num = 1f;
			IL_0050:
			return math.min(1f, concentration / num);
		}

		// Token: 0x06007225 RID: 29221 RVA: 0x003DBCE8 File Offset: 0x003D9EE8
		[Preserve]
		protected override void OnUpdate()
		{
			uint updateFrame = SimulationUtils.GetUpdateFrame(this.m_SimulationSystem.frameIndex, EconomyUtils.kCompanyUpdatesPerDay, 16);
			ExtractorCompanySystem.ExtractorJob extractorJob = default(ExtractorCompanySystem.ExtractorJob);
			extractorJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			extractorJob.m_CompanyResourceType = InternalCompilerInterface.GetBufferTypeHandle<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferTypeHandle, ref base.CheckedStateRef);
			extractorJob.m_ExtractorAreas = InternalCompilerInterface.GetComponentLookup<Extractor>(ref this.__TypeHandle.__Game_Areas_Extractor_RW_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_GeometryData = InternalCompilerInterface.GetComponentLookup<Geometry>(ref this.__TypeHandle.__Game_Areas_Geometry_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_CompanyStatisticType = InternalCompilerInterface.GetComponentTypeHandle<CompanyStatisticData>(ref this.__TypeHandle.__Game_Companies_CompanyStatisticData_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			extractorJob.m_EmployeeType = InternalCompilerInterface.GetBufferTypeHandle<Employee>(ref this.__TypeHandle.__Game_Companies_Employee_RO_BufferTypeHandle, ref base.CheckedStateRef);
			extractorJob.m_PropertyType = InternalCompilerInterface.GetComponentTypeHandle<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			extractorJob.m_UpdateFrameType = InternalCompilerInterface.GetSharedComponentTypeHandle<UpdateFrame>(ref this.__TypeHandle.__Game_Simulation_UpdateFrame_SharedComponentTypeHandle, ref base.CheckedStateRef);
			extractorJob.m_TaxPayerType = InternalCompilerInterface.GetComponentTypeHandle<TaxPayer>(ref this.__TypeHandle.__Game_Agents_TaxPayer_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			extractorJob.m_IndustrialProcessDatas = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_StorageLimitDatas = InternalCompilerInterface.GetComponentLookup<StorageLimitData>(ref this.__TypeHandle.__Game_Companies_StorageLimitData_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_BuildingEfficiencies = InternalCompilerInterface.GetBufferLookup<Efficiency>(ref this.__TypeHandle.__Game_Buildings_Efficiency_RW_BufferLookup, ref base.CheckedStateRef);
			extractorJob.m_WorkplaceDatas = InternalCompilerInterface.GetComponentLookup<WorkplaceData>(ref this.__TypeHandle.__Game_Prefabs_WorkplaceData_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_SpawnableDatas = InternalCompilerInterface.GetComponentLookup<SpawnableBuildingData>(ref this.__TypeHandle.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_Attached = InternalCompilerInterface.GetComponentLookup<Attached>(ref this.__TypeHandle.__Game_Objects_Attached_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_SubAreas = InternalCompilerInterface.GetBufferLookup<Game.Areas.SubArea>(ref this.__TypeHandle.__Game_Areas_SubArea_RO_BufferLookup, ref base.CheckedStateRef);
			extractorJob.m_InstalledUpgrades = InternalCompilerInterface.GetBufferLookup<InstalledUpgrade>(ref this.__TypeHandle.__Game_Buildings_InstalledUpgrade_RO_BufferLookup, ref base.CheckedStateRef);
			extractorJob.m_CityModifiers = InternalCompilerInterface.GetBufferLookup<CityModifier>(ref this.__TypeHandle.__Game_City_CityModifier_RO_BufferLookup, ref base.CheckedStateRef);
			extractorJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_ExtractorAreaDatas = InternalCompilerInterface.GetComponentLookup<ExtractorAreaData>(ref this.__TypeHandle.__Game_Prefabs_ExtractorAreaData_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_Citizens = InternalCompilerInterface.GetComponentLookup<Citizen>(ref this.__TypeHandle.__Game_Citizens_Citizen_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_SubRouteBufs = InternalCompilerInterface.GetBufferLookup<SubRoute>(ref this.__TypeHandle.__Game_Routes_SubRoute_RO_BufferLookup, ref base.CheckedStateRef);
			extractorJob.m_RouteWaypointBufs = InternalCompilerInterface.GetBufferLookup<RouteWaypoint>(ref this.__TypeHandle.__Game_Routes_RouteWaypoint_RO_BufferLookup, ref base.CheckedStateRef);
			extractorJob.m_Connecteds = InternalCompilerInterface.GetComponentLookup<Connected>(ref this.__TypeHandle.__Game_Routes_Connected_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_RouteData = InternalCompilerInterface.GetComponentLookup<Route>(ref this.__TypeHandle.__Game_Routes_Route_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_Owners = InternalCompilerInterface.GetComponentLookup<Owner>(ref this.__TypeHandle.__Game_Common_Owner_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_ExtractorFacilityDatas = InternalCompilerInterface.GetComponentLookup<ExtractorFacilityData>(ref this.__TypeHandle.__Game_Prefabs_ExtractorFacilityData_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_ServiceUpgradeData = InternalCompilerInterface.GetComponentLookup<Game.Buildings.ServiceUpgrade>(ref this.__TypeHandle.__Game_Buildings_ServiceUpgrade_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_Edges = InternalCompilerInterface.GetComponentLookup<Edge>(ref this.__TypeHandle.__Game_Net_Edge_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_PlaceableObjectDatas = InternalCompilerInterface.GetComponentLookup<PlaceableObjectData>(ref this.__TypeHandle.__Game_Prefabs_PlaceableObjectData_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_ResourceConnectionData = InternalCompilerInterface.GetComponentLookup<Game.Net.ResourceConnection>(ref this.__TypeHandle.__Game_Net_ResourceConnection_RW_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_SubNets = InternalCompilerInterface.GetBufferLookup<Game.Net.SubNet>(ref this.__TypeHandle.__Game_Net_SubNet_RO_BufferLookup, ref base.CheckedStateRef);
			extractorJob.m_ResourcePrefabs = this.m_ResourceSystem.GetPrefabs();
			extractorJob.m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef);
			extractorJob.m_TaxRates = this.m_TaxSystem.GetTaxRates();
			extractorJob.m_EconomyParameters = this.__query_1012523228_0.GetSingleton<EconomyParameterData>();
			extractorJob.m_ExtractorParameters = this.__query_1012523228_1.GetSingleton<ExtractorParameterData>();
			extractorJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter();
			extractorJob.m_City = this.m_CitySystem.City;
			extractorJob.m_RandomSeed = RandomSeed.Next();
			extractorJob.m_UpdateFrameIndex = updateFrame;
            extractorJob.m_ShouldCheckOffshoreOilProduce = false;
			extractorJob.m_ShouldCheckProducedFish = false;
			extractorJob.m_OffshoreOilProduceCounter = this.m_AchievementTriggerSystem.m_OffshoreOilProduceCounter.ToConcurrent();
			extractorJob.m_ProducedFishCounter = this.m_AchievementTriggerSystem.m_ProducedFishCounter.ToConcurrent();
			JobHandle jobHandle;
			extractorJob.m_ProducedResources = this.m_ProcessingCompanySystem.GetProducedResourcesArray(out jobHandle);
			JobHandle jobHandle2;
			extractorJob.m_ProductionQueue = this.m_ProductionSpecializationSystem.GetQueue(out jobHandle2).AsParallelWriter();
			JobHandle jobHandle3;
			extractorJob.m_ProductionChainQueue = this.m_CityProductionStatisticSystem.GetConsumptionQueue(out jobHandle3).AsParallelWriter();
			extractorJob.m_DeliveryTruckSelectData = this.m_VehicleCapacitySystem.GetDeliveryTruckSelectData();
			ExtractorCompanySystem.ExtractorJob extractorJob2 = extractorJob;
            extractorJob.m_SmallCityCompany = SmallCity<SCCompany>.Create(ref base.CheckedStateRef);
            base.Dependency = extractorJob2.ScheduleParallel(this.m_CompanyGroup, JobUtils.CombineDependencies(jobHandle, jobHandle2, base.Dependency, jobHandle3));
			this.m_ProcessingCompanySystem.AddProducedResourcesReader(base.Dependency);
			this.m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
			this.m_TaxSystem.AddReader(base.Dependency);
			this.m_CityProductionStatisticSystem.AddChainWriter(base.Dependency);
		}

		// Token: 0x06007226 RID: 29222 RVA: 0x003DC2B8 File Offset: 0x003DA4B8
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			this.__query_1012523228_0 = entityQueryBuilder.WithAll<EconomyParameterData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			this.__query_1012523228_1 = entityQueryBuilder.WithAll<ExtractorParameterData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			entityQueryBuilder.Dispose();
		}

		// Token: 0x06007227 RID: 29223 RVA: 0x003DC329 File Offset: 0x003DA529
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x06007228 RID: 29224 RVA: 0x00006FF3 File Offset: 0x000051F3
		[Preserve]
		public ExtractorCompanySystem()
		{
		}

		// Token: 0x0400A6BA RID: 42682
		private SimulationSystem m_SimulationSystem;

		// Token: 0x0400A6BB RID: 42683
		private EndFrameBarrier m_EndFrameBarrier;

		// Token: 0x0400A6BC RID: 42684
		private TaxSystem m_TaxSystem;

		// Token: 0x0400A6BD RID: 42685
		private ResourceSystem m_ResourceSystem;

		// Token: 0x0400A6BE RID: 42686
		private VehicleCapacitySystem m_VehicleCapacitySystem;

		// Token: 0x0400A6BF RID: 42687
		private ProcessingCompanySystem m_ProcessingCompanySystem;

		// Token: 0x0400A6C0 RID: 42688
		private ProductionSpecializationSystem m_ProductionSpecializationSystem;

		// Token: 0x0400A6C1 RID: 42689
		private AchievementTriggerSystem m_AchievementTriggerSystem;

		// Token: 0x0400A6C2 RID: 42690
		private CitySystem m_CitySystem;

		// Token: 0x0400A6C3 RID: 42691
		private CityProductionStatisticSystem m_CityProductionStatisticSystem;

		// Token: 0x0400A6C4 RID: 42692
		private EntityQuery m_CompanyGroup;

		// Token: 0x0400A6C5 RID: 42693
		private ExtractorCompanySystem.TypeHandle __TypeHandle;

		// Token: 0x0400A6C6 RID: 42694
		private EntityQuery __query_1012523228_0;

		// Token: 0x0400A6C7 RID: 42695
		private EntityQuery __query_1012523228_1;

		// Token: 0x020016C4 RID: 5828
		[BurstCompile]
		private struct ExtractorJob : IJobChunk
		{
            // Token: 0x06007229 RID: 29225 RVA: 0x003DC350 File Offset: 0x003DA550
            public SmallCity<SCCompany> m_SmallCityCompany;
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				if (chunk.GetSharedComponent<UpdateFrame>(this.m_UpdateFrameType).m_Index != this.m_UpdateFrameIndex)
				{
					return;
				}
				Unity.Mathematics.Random random = this.m_RandomSeed.GetRandom(unfilteredChunkIndex);
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				BufferAccessor<Resources> bufferAccessor = chunk.GetBufferAccessor<Resources>(ref this.m_CompanyResourceType);
				BufferAccessor<Employee> bufferAccessor2 = chunk.GetBufferAccessor<Employee>(ref this.m_EmployeeType);
				NativeArray<PropertyRenter> nativeArray2 = chunk.GetNativeArray<PropertyRenter>(ref this.m_PropertyType);
				NativeArray<TaxPayer> nativeArray3 = chunk.GetNativeArray<TaxPayer>(ref this.m_TaxPayerType);
				DynamicBuffer<CityModifier> dynamicBuffer = this.m_CityModifiers[this.m_City];
				NativeArray<CompanyStatisticData> nativeArray4 = chunk.GetNativeArray<CompanyStatisticData>(ref this.m_CompanyStatisticType);
				for (int i = 0; i < chunk.Count; i++)
				{
					Entity entity = nativeArray[i];
					Entity property = nativeArray2[i].m_Property;
					DynamicBuffer<Resources> dynamicBuffer2 = bufferAccessor[i];
					Entity prefab = this.m_Prefabs[entity].m_Prefab;
					Entity prefab2 = this.m_Prefabs[property].m_Prefab;
					IndustrialProcessData industrialProcessData = this.m_IndustrialProcessDatas[prefab];
					StorageLimitData storageLimitData = this.m_StorageLimitDatas[prefab];
					StorageLimitData storageLimitData2;
					if (this.m_Attached.HasComponent(property) && this.m_InstalledUpgrades.HasBuffer(this.m_Attached[property].m_Parent) && UpgradeUtils.TryGetCombinedComponent<StorageLimitData>(this.m_Attached[property].m_Parent, out storageLimitData2, ref this.m_Prefabs, ref this.m_StorageLimitDatas, ref this.m_InstalledUpgrades))
					{
						storageLimitData.m_Limit += storageLimitData2.m_Limit;
					}
					WorkplaceData workplaceData = this.m_WorkplaceDatas[prefab];
                    m_SmallCityCompany.Get().AdjustStorage(entity, ref storageLimitData.m_Limit, out _, out _);
                    SpawnableBuildingData spawnableBuildingData = this.m_SpawnableDatas[prefab2];
					int totalStorageUsed = EconomyUtils.GetTotalStorageUsed(dynamicBuffer2);
                    int num = math.max(0, storageLimitData.m_Limit - totalStorageUsed);
                    if (this.m_Attached.HasComponent(property))
					{
						Entity parent = this.m_Attached[property].m_Parent;
						float num2;
						float num3;
						bool bestConcentration = ExtractorCompanySystem.GetBestConcentration(industrialProcessData.m_Output.m_Resource, parent, ref this.m_SubAreas, ref this.m_InstalledUpgrades, ref this.m_ExtractorAreas, ref this.m_GeometryData, ref this.m_Prefabs, ref this.m_ExtractorAreaDatas, this.m_ExtractorParameters, this.m_ResourcePrefabs, ref this.m_ResourceDatas, out num2, out num3);
						float num4 = 1f;
						DynamicBuffer<Efficiency> dynamicBuffer3;
						if (this.m_BuildingEfficiencies.TryGetBuffer(property, out dynamicBuffer3))
						{
							if (industrialProcessData.m_Output.m_Resource == Resource.Fish)
							{
								float num5 = 100f;
								CityUtils.ApplyModifier(ref num5, dynamicBuffer, CityModifierType.IndustrialFishHubEfficiency);
								BuildingUtils.SetEfficiencyFactor(dynamicBuffer3, EfficiencyFactor.CityModifierFishHub, num5 / 100f);
							}
							BuildingUtils.SetEfficiencyFactor(dynamicBuffer3, EfficiencyFactor.NaturalResources, num2);
							num4 = BuildingUtils.GetEfficiency(dynamicBuffer3);
						}
						if (bestConcentration)
						{
							int companyProductionPerDay = EconomyUtils.GetCompanyProductionPerDay(num4, true, bufferAccessor2[i], industrialProcessData, this.m_ResourcePrefabs, ref this.m_ResourceDatas, ref this.m_Citizens, ref this.m_EconomyParameters, default(ServiceAvailable), default(ServiceCompanyData));
							float num6 = 1f * (float)companyProductionPerDay / (float)EconomyUtils.kCompanyUpdatesPerDay;
							num6 = math.min((float)num, num6);
							float num7 = 0f;
							bool requireNaturalResource = this.m_ResourceDatas[this.m_ResourcePrefabs[industrialProcessData.m_Output.m_Resource]].m_RequireNaturalResource;
							DynamicBuffer<Game.Areas.SubArea> dynamicBuffer4;
							if (this.m_SubAreas.TryGetBuffer(parent, out dynamicBuffer4))
							{
								for (int j = 0; j < dynamicBuffer4.Length; j++)
								{
									num7 += this.ProcessArea(dynamicBuffer4[j].m_Area, num6, num2, num3, requireNaturalResource);
								}
							}
							DynamicBuffer<InstalledUpgrade> dynamicBuffer5;
							if (this.m_InstalledUpgrades.TryGetBuffer(parent, out dynamicBuffer5))
							{
								for (int k = 0; k < dynamicBuffer5.Length; k++)
								{
									if (!BuildingUtils.CheckOption(dynamicBuffer5[k], BuildingOption.Inactive))
									{
										Entity @null = Entity.Null;
										PrefabRef prefabRef;
										ExtractorFacilityData extractorFacilityData;
										DynamicBuffer<Game.Areas.SubArea> dynamicBuffer6;
										if (this.m_Prefabs.TryGetComponent(dynamicBuffer5[k].m_Upgrade, out prefabRef) && this.m_ExtractorFacilityDatas.TryGetComponent(prefabRef.m_Prefab, out extractorFacilityData))
										{
											if ((extractorFacilityData.m_Requirements & ExtractorRequirementFlags.RouteConnect) != ExtractorRequirementFlags.None && !this.CheckHaveValidRoute(parent, dynamicBuffer5[k].m_Upgrade, out @null))
											{
												goto IL_0554;
											}
											if ((extractorFacilityData.m_Requirements & ExtractorRequirementFlags.NetConnect) != ExtractorRequirementFlags.None)
											{
												bool flag;
												if (!this.FindResourceConnectionNode(dynamicBuffer5[k].m_Upgrade, out @null, out flag))
												{
													goto IL_0554;
												}
												if (!flag)
												{
													goto IL_0554;
												}
											}
										}
										else if (this.m_SubAreas.TryGetBuffer(dynamicBuffer5[k].m_Upgrade, out dynamicBuffer6))
										{
											bool flag2 = false;
											for (int l = 0; l < dynamicBuffer6.Length; l++)
											{
												PrefabRef prefabRef2;
												ExtractorAreaData extractorAreaData;
												if (this.m_Prefabs.TryGetComponent(dynamicBuffer6[l].m_Area, out prefabRef2) && this.m_ExtractorAreaDatas.TryGetComponent(prefabRef2.m_Prefab, out extractorAreaData) && extractorAreaData.m_MapFeature == MapFeature.Fish)
												{
													flag2 = true;
													break;
												}
											}
											Entity entity2;
											if (flag2 && !this.CheckHaveValidRoute(parent, dynamicBuffer5[k].m_Upgrade, out entity2))
											{
												goto IL_0554;
											}
										}
										if (this.m_SubAreas.TryGetBuffer(dynamicBuffer5[k].m_Upgrade, out dynamicBuffer4))
										{
											float num8 = 0f;
											for (int m = 0; m < dynamicBuffer4.Length; m++)
											{
												num8 += this.ProcessArea(dynamicBuffer4[m].m_Area, num6, num2, num3, requireNaturalResource);
											}
											num7 += num8;
											Game.Net.ResourceConnection resourceConnection;
											if (this.m_ResourceConnectionData.TryGetComponent(@null, out resourceConnection))
											{
												resourceConnection.m_Flow.y = resourceConnection.m_Flow.y | (MathUtils.RoundToIntRandom(ref random, num8) << 1);
												this.m_ResourceConnectionData[@null] = resourceConnection;
											}
										}
									}
									IL_0554:;
								}
							}
							int num9 = math.min(num, MathUtils.RoundToIntRandom(ref random, num7));
							ResourceStack output = industrialProcessData.m_Output;
							int industrialTaxRate = TaxSystem.GetIndustrialTaxRate(output.m_Resource, this.m_TaxRates);
							if (num9 > 0)
							{
								ref TaxPayer ptr = ref nativeArray3.ElementAt(i);
								int num10 = EconomyUtils.GetCompanyProfitPerDay(num4, true, bufferAccessor2[i], industrialProcessData, this.m_ResourcePrefabs, ref this.m_ResourceDatas, ref this.m_Citizens, ref this.m_EconomyParameters, default(ServiceAvailable), default(ServiceCompanyData)) / EconomyUtils.kCompanyUpdatesPerDay;
								if (num10 > 0)
								{
									ptr.m_AverageTaxRate = (int)math.round(math.lerp((float)ptr.m_AverageTaxRate, (float)industrialTaxRate, (float)num10 / (float)(num10 + ptr.m_UntaxedIncome)));
									ptr.m_UntaxedIncome += num10;
								}
							}
							CompanyStatisticData companyStatisticData = nativeArray4[i];
							companyStatisticData.m_LastUpdateProduce = num9 * EconomyUtils.kCompanyUpdatesPerDay;
							nativeArray4[i] = companyStatisticData;
							this.AddProducedResource(output.m_Resource, num9);
							if (this.m_ShouldCheckOffshoreOilProduce && output.m_Resource == Resource.Oil && this.m_PlaceableObjectDatas.HasComponent(prefab2) && (this.m_PlaceableObjectDatas[prefab2].m_Flags & Game.Objects.PlacementFlags.Shoreline) != Game.Objects.PlacementFlags.None)
							{
								this.m_OffshoreOilProduceCounter.Increment(num9);
							}
							else if (this.m_ShouldCheckProducedFish && output.m_Resource == Resource.Fish)
							{
								this.m_ProducedFishCounter.Increment(num9);
							}
							int num11 = EconomyUtils.AddResources(output.m_Resource, num9, dynamicBuffer2);
							this.m_ProductionChainQueue.Enqueue(new CityProductionStatisticSystem.CompanyProcessingEvent
							{
								m_Consume1 = industrialProcessData.m_Input1.m_Resource,
								m_Consume2 = industrialProcessData.m_Input2.m_Resource,
								m_Produce = industrialProcessData.m_Output.m_Resource,
								m_Consume2Amount = 0,
								m_Consume1Amount = 0,
								m_ProduceAmount = num9
							});
							if (num < 100 || num11 > 3 * storageLimitData.m_Limit / 4)
							{
								int num12;
								int num13;
								this.m_DeliveryTruckSelectData.GetCapacityRange(output.m_Resource, out num12, out num13);
								this.m_CommandBuffer.AddComponent<ResourceExporter>(unfilteredChunkIndex, entity, new ResourceExporter
								{
									m_Resource = output.m_Resource,
									m_Amount = math.min(num13, storageLimitData.m_Limit / 2)
								});
							}
						}
					}
				}
			}

			// Token: 0x0600722A RID: 29226 RVA: 0x003DCB2C File Offset: 0x003DAD2C
			private bool FindResourceConnectionNode(Entity ownerEntity, out Entity node, out bool connected)
			{
				DynamicBuffer<Game.Net.SubNet> dynamicBuffer;
				if (this.m_SubNets.TryGetBuffer(ownerEntity, out dynamicBuffer))
				{
					for (int i = 0; i < dynamicBuffer.Length; i++)
					{
						Game.Net.SubNet subNet = dynamicBuffer[i];
						Game.Net.ResourceConnection resourceConnection;
						if (!this.m_ServiceUpgradeData.HasComponent(subNet.m_SubNet) && !this.m_Edges.HasComponent(subNet.m_SubNet) && this.m_ResourceConnectionData.TryGetComponent(subNet.m_SubNet, out resourceConnection))
						{
							node = subNet.m_SubNet;
							connected = (resourceConnection.m_Flow.y & 1) != 0;
							return true;
						}
					}
				}
				node = Entity.Null;
				connected = false;
				return false;
			}

			// Token: 0x0600722B RID: 29227 RVA: 0x003DCBD0 File Offset: 0x003DADD0
			private bool CheckHaveValidRoute(Entity placeholderEntity, Entity upgradeEntity, out Entity stopObject)
			{
				bool flag = false;
				bool flag2 = false;
				stopObject = Entity.Null;
				DynamicBuffer<SubRoute> dynamicBuffer;
				if (this.m_SubRouteBufs.TryGetBuffer(placeholderEntity, out dynamicBuffer))
				{
					for (int i = 0; i < dynamicBuffer.Length; i++)
					{
						flag = false;
						flag2 = false;
						Route route;
						DynamicBuffer<RouteWaypoint> dynamicBuffer2;
						if (this.m_RouteData.TryGetComponent(dynamicBuffer[i].m_Route, out route) && this.m_RouteWaypointBufs.TryGetBuffer(dynamicBuffer[i].m_Route, out dynamicBuffer2) && !RouteUtils.CheckOption(route, RouteOption.Inactive))
						{
							for (int j = 0; j < dynamicBuffer2.Length; j++)
							{
								Entity waypoint = dynamicBuffer2[j].m_Waypoint;
								if (this.m_Connecteds.HasComponent(waypoint) && this.m_Owners.HasComponent(this.m_Connecteds[waypoint].m_Connected))
								{
									if (this.m_Owners[this.m_Connecteds[waypoint].m_Connected].m_Owner == upgradeEntity)
									{
										flag = true;
									}
									else if (this.m_Edges.HasComponent(this.m_Owners[this.m_Connecteds[waypoint].m_Connected].m_Owner))
									{
										stopObject = this.m_Connecteds[waypoint].m_Connected;
										flag2 = true;
									}
								}
							}
						}
						if (flag && flag2)
						{
							break;
						}
					}
				}
				return flag && flag2;
			}

			// Token: 0x0600722C RID: 29228 RVA: 0x003DCD44 File Offset: 0x003DAF44
			private unsafe void AddProducedResource(Resource resource, int amount)
			{
				if (resource != Resource.NoResource)
				{
					long* ptr = (long*)this.m_ProducedResources.GetUnsafePtr<long>();
					ptr += EconomyUtils.GetResourceIndex(resource);
					Interlocked.Add(ref *ptr, (long)amount);
					this.m_ProductionQueue.Enqueue(new ProductionSpecializationSystem.ProducedResource
					{
						m_Resource = resource,
						m_Amount = amount
					});
				}
			}

			// Token: 0x0600722D RID: 29229 RVA: 0x003DCD9C File Offset: 0x003DAF9C
			private float ProcessArea(Entity area, float totalProduced, float totalConcentration, float totalSize, bool requireNaturalResources)
			{
				Extractor extractor;
				Geometry geometry;
				if (!this.m_ExtractorAreas.TryGetComponent(area, out extractor) || !this.m_GeometryData.TryGetComponent(area, out geometry))
				{
					return 0f;
				}
				float num = totalProduced * geometry.m_SurfaceArea / math.max(1f, totalConcentration * totalSize);
				float num2 = 1f;
				Entity prefab = this.m_Prefabs[area].m_Prefab;
				ExtractorAreaData extractorAreaData;
				bool flag = this.m_ExtractorAreaDatas.TryGetComponent(prefab, out extractorAreaData);
				if (flag)
				{
					num2 = extractorAreaData.m_WorkAmountFactor;
				}
				if (requireNaturalResources && flag && extractorAreaData.m_RequireNaturalResource)
				{
					float num3 = extractor.m_ResourceAmount - extractor.m_ExtractedAmount;
					float num4 = ExtractorCompanySystem.GetEffectiveConcentration(this.m_ExtractorParameters, extractorAreaData.m_MapFeature, extractor.m_MaxConcentration);
					num4 = math.min(1f, num4);
					num = math.clamp(num * num4, 0f, num3);
				}
				float num5 = this.GetExtractionMultiplier(area) * num;
				extractor.m_ExtractedAmount += num5;
				extractor.m_TotalExtracted += num5;
				extractor.m_WorkAmount += num * num2;
				this.m_ExtractorAreas[area] = extractor;
				return num;
			}

			// Token: 0x0600722E RID: 29230 RVA: 0x003DCEB8 File Offset: 0x003DB0B8
			private float GetExtractionMultiplier(Entity subArea)
			{
				float num = 1f;
				PrefabRef prefabRef;
				ExtractorAreaData extractorAreaData;
				if (this.m_Prefabs.TryGetComponent(subArea, out prefabRef) && this.m_ExtractorAreaDatas.TryGetComponent(prefabRef, out extractorAreaData))
				{
					MapFeature mapFeature = extractorAreaData.m_MapFeature;
					if (mapFeature != MapFeature.FertileLand)
					{
						if (mapFeature != MapFeature.Forest)
						{
							if (mapFeature != MapFeature.Fish)
							{
								num = 1f;
							}
							else
							{
								num = this.m_ExtractorParameters.m_FishConsumption;
							}
						}
						else
						{
							num = this.m_ExtractorParameters.m_ForestConsumption;
						}
					}
					else
					{
						num = this.m_ExtractorParameters.m_FertilityConsumption;
					}
				}
				return num;
			}

			// Token: 0x0600722F RID: 29231 RVA: 0x003DCF36 File Offset: 0x003DB136
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400A6C8 RID: 42696
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400A6C9 RID: 42697
			[ReadOnly]
			public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

			// Token: 0x0400A6CA RID: 42698
			public BufferTypeHandle<Resources> m_CompanyResourceType;

			// Token: 0x0400A6CB RID: 42699
			[ReadOnly]
			public BufferTypeHandle<Employee> m_EmployeeType;

			// Token: 0x0400A6CC RID: 42700
			[ReadOnly]
			public ComponentTypeHandle<PropertyRenter> m_PropertyType;

			// Token: 0x0400A6CD RID: 42701
			public ComponentTypeHandle<CompanyStatisticData> m_CompanyStatisticType;

			// Token: 0x0400A6CE RID: 42702
			public ComponentTypeHandle<TaxPayer> m_TaxPayerType;

			// Token: 0x0400A6CF RID: 42703
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> m_IndustrialProcessDatas;

			// Token: 0x0400A6D0 RID: 42704
			[ReadOnly]
			public ComponentLookup<StorageLimitData> m_StorageLimitDatas;

			// Token: 0x0400A6D1 RID: 42705
			[NativeDisableParallelForRestriction]
			public BufferLookup<Efficiency> m_BuildingEfficiencies;

			// Token: 0x0400A6D2 RID: 42706
			[ReadOnly]
			public ComponentLookup<WorkplaceData> m_WorkplaceDatas;

			// Token: 0x0400A6D3 RID: 42707
			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> m_SpawnableDatas;

			// Token: 0x0400A6D4 RID: 42708
			[ReadOnly]
			public ComponentLookup<Attached> m_Attached;

			// Token: 0x0400A6D5 RID: 42709
			[ReadOnly]
			public BufferLookup<Game.Areas.SubArea> m_SubAreas;

			// Token: 0x0400A6D6 RID: 42710
			[ReadOnly]
			public BufferLookup<SubRoute> m_SubRouteBufs;

			// Token: 0x0400A6D7 RID: 42711
			[ReadOnly]
			public BufferLookup<Game.Prefabs.SubNet> m_SubNetsBufs;

			// Token: 0x0400A6D8 RID: 42712
			[ReadOnly]
			public BufferLookup<RouteWaypoint> m_RouteWaypointBufs;

			// Token: 0x0400A6D9 RID: 42713
			[ReadOnly]
			public ComponentLookup<Connected> m_Connecteds;

			// Token: 0x0400A6DA RID: 42714
			[ReadOnly]
			public ComponentLookup<Route> m_RouteData;

			// Token: 0x0400A6DB RID: 42715
			[ReadOnly]
			public ComponentLookup<Owner> m_Owners;

			// Token: 0x0400A6DC RID: 42716
			[ReadOnly]
			public ComponentLookup<ExtractorFacilityData> m_ExtractorFacilityDatas;

			// Token: 0x0400A6DD RID: 42717
			[ReadOnly]
			public BufferLookup<InstalledUpgrade> m_InstalledUpgrades;

			// Token: 0x0400A6DE RID: 42718
			[ReadOnly]
			public BufferLookup<CityModifier> m_CityModifiers;

			// Token: 0x0400A6DF RID: 42719
			[NativeDisableParallelForRestriction]
			public ComponentLookup<Extractor> m_ExtractorAreas;

			// Token: 0x0400A6E0 RID: 42720
			[ReadOnly]
			public ComponentLookup<Geometry> m_GeometryData;

			// Token: 0x0400A6E1 RID: 42721
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_Prefabs;

			// Token: 0x0400A6E2 RID: 42722
			[ReadOnly]
			public ComponentLookup<ExtractorAreaData> m_ExtractorAreaDatas;

			// Token: 0x0400A6E3 RID: 42723
			[ReadOnly]
			public ComponentLookup<Citizen> m_Citizens;

			// Token: 0x0400A6E4 RID: 42724
			[ReadOnly]
			public ComponentLookup<Game.Buildings.ServiceUpgrade> m_ServiceUpgradeData;

			// Token: 0x0400A6E5 RID: 42725
			[ReadOnly]
			public ComponentLookup<Edge> m_Edges;

			// Token: 0x0400A6E6 RID: 42726
			[ReadOnly]
			public ComponentLookup<PlaceableObjectData> m_PlaceableObjectDatas;

			// Token: 0x0400A6E7 RID: 42727
			[NativeDisableParallelForRestriction]
			public ComponentLookup<Game.Net.ResourceConnection> m_ResourceConnectionData;

			// Token: 0x0400A6E8 RID: 42728
			[ReadOnly]
			public BufferLookup<Game.Net.SubNet> m_SubNets;

			// Token: 0x0400A6E9 RID: 42729
			public EconomyParameterData m_EconomyParameters;

			// Token: 0x0400A6EA RID: 42730
			public ExtractorParameterData m_ExtractorParameters;

			// Token: 0x0400A6EB RID: 42731
			[ReadOnly]
			public NativeArray<int> m_TaxRates;

			// Token: 0x0400A6EC RID: 42732
			[ReadOnly]
			public ResourcePrefabs m_ResourcePrefabs;

			// Token: 0x0400A6ED RID: 42733
			[ReadOnly]
			public ComponentLookup<ResourceData> m_ResourceDatas;

			// Token: 0x0400A6EE RID: 42734
			public RandomSeed m_RandomSeed;

			// Token: 0x0400A6EF RID: 42735
			public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

			// Token: 0x0400A6F0 RID: 42736
			public uint m_UpdateFrameIndex;

			// Token: 0x0400A6F1 RID: 42737
			public NativeArray<long> m_ProducedResources;

			// Token: 0x0400A6F2 RID: 42738
			[ReadOnly]
			public bool m_ShouldCheckOffshoreOilProduce;

			// Token: 0x0400A6F3 RID: 42739
			[ReadOnly]
			public bool m_ShouldCheckProducedFish;

			// Token: 0x0400A6F4 RID: 42740
			public NativeCounter.Concurrent m_OffshoreOilProduceCounter;

			// Token: 0x0400A6F5 RID: 42741
			public NativeCounter.Concurrent m_ProducedFishCounter;

			// Token: 0x0400A6F6 RID: 42742
			public NativeQueue<ProductionSpecializationSystem.ProducedResource>.ParallelWriter m_ProductionQueue;

			// Token: 0x0400A6F7 RID: 42743
			public NativeQueue<CityProductionStatisticSystem.CompanyProcessingEvent>.ParallelWriter m_ProductionChainQueue;

			// Token: 0x0400A6F8 RID: 42744
			[ReadOnly]
			public Entity m_City;

			// Token: 0x0400A6F9 RID: 42745
			[ReadOnly]
			public DeliveryTruckSelectData m_DeliveryTruckSelectData;
		}

		// Token: 0x020016C5 RID: 5829
		private struct TypeHandle
		{
			// Token: 0x06007230 RID: 29232 RVA: 0x003DCF44 File Offset: 0x003DB144
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Economy_Resources_RW_BufferTypeHandle = state.GetBufferTypeHandle<Resources>(false);
				this.__Game_Areas_Extractor_RW_ComponentLookup = state.GetComponentLookup<Extractor>(false);
				this.__Game_Areas_Geometry_RO_ComponentLookup = state.GetComponentLookup<Geometry>(true);
				this.__Game_Companies_CompanyStatisticData_RW_ComponentTypeHandle = state.GetComponentTypeHandle<CompanyStatisticData>(false);
				this.__Game_Companies_Employee_RO_BufferTypeHandle = state.GetBufferTypeHandle<Employee>(true);
				this.__Game_Buildings_PropertyRenter_RO_ComponentTypeHandle = state.GetComponentTypeHandle<PropertyRenter>(true);
				this.__Game_Simulation_UpdateFrame_SharedComponentTypeHandle = state.GetSharedComponentTypeHandle<UpdateFrame>();
				this.__Game_Agents_TaxPayer_RW_ComponentTypeHandle = state.GetComponentTypeHandle<TaxPayer>(false);
				this.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup = state.GetComponentLookup<IndustrialProcessData>(true);
				this.__Game_Companies_StorageLimitData_RO_ComponentLookup = state.GetComponentLookup<StorageLimitData>(true);
				this.__Game_Buildings_Efficiency_RW_BufferLookup = state.GetBufferLookup<Efficiency>(false);
				this.__Game_Prefabs_WorkplaceData_RO_ComponentLookup = state.GetComponentLookup<WorkplaceData>(true);
				this.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup = state.GetComponentLookup<SpawnableBuildingData>(true);
				this.__Game_Objects_Attached_RO_ComponentLookup = state.GetComponentLookup<Attached>(true);
				this.__Game_Areas_SubArea_RO_BufferLookup = state.GetBufferLookup<Game.Areas.SubArea>(true);
				this.__Game_Buildings_InstalledUpgrade_RO_BufferLookup = state.GetBufferLookup<InstalledUpgrade>(true);
				this.__Game_City_CityModifier_RO_BufferLookup = state.GetBufferLookup<CityModifier>(true);
				this.__Game_Prefabs_PrefabRef_RO_ComponentLookup = state.GetComponentLookup<PrefabRef>(true);
				this.__Game_Prefabs_ExtractorAreaData_RO_ComponentLookup = state.GetComponentLookup<ExtractorAreaData>(true);
				this.__Game_Citizens_Citizen_RO_ComponentLookup = state.GetComponentLookup<Citizen>(true);
				this.__Game_Routes_SubRoute_RO_BufferLookup = state.GetBufferLookup<SubRoute>(true);
				this.__Game_Routes_RouteWaypoint_RO_BufferLookup = state.GetBufferLookup<RouteWaypoint>(true);
				this.__Game_Routes_Connected_RO_ComponentLookup = state.GetComponentLookup<Connected>(true);
				this.__Game_Routes_Route_RO_ComponentLookup = state.GetComponentLookup<Route>(true);
				this.__Game_Common_Owner_RO_ComponentLookup = state.GetComponentLookup<Owner>(true);
				this.__Game_Prefabs_ExtractorFacilityData_RO_ComponentLookup = state.GetComponentLookup<ExtractorFacilityData>(true);
				this.__Game_Buildings_ServiceUpgrade_RO_ComponentLookup = state.GetComponentLookup<Game.Buildings.ServiceUpgrade>(true);
				this.__Game_Net_Edge_RO_ComponentLookup = state.GetComponentLookup<Edge>(true);
				this.__Game_Prefabs_PlaceableObjectData_RO_ComponentLookup = state.GetComponentLookup<PlaceableObjectData>(true);
				this.__Game_Net_ResourceConnection_RW_ComponentLookup = state.GetComponentLookup<Game.Net.ResourceConnection>(false);
				this.__Game_Net_SubNet_RO_BufferLookup = state.GetBufferLookup<Game.Net.SubNet>(true);
				this.__Game_Prefabs_ResourceData_RO_ComponentLookup = state.GetComponentLookup<ResourceData>(true);
			}

			// Token: 0x0400A6FA RID: 42746
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			// Token: 0x0400A6FB RID: 42747
			public BufferTypeHandle<Resources> __Game_Economy_Resources_RW_BufferTypeHandle;

			// Token: 0x0400A6FC RID: 42748
			public ComponentLookup<Extractor> __Game_Areas_Extractor_RW_ComponentLookup;

			// Token: 0x0400A6FD RID: 42749
			[ReadOnly]
			public ComponentLookup<Geometry> __Game_Areas_Geometry_RO_ComponentLookup;

			// Token: 0x0400A6FE RID: 42750
			public ComponentTypeHandle<CompanyStatisticData> __Game_Companies_CompanyStatisticData_RW_ComponentTypeHandle;

			// Token: 0x0400A6FF RID: 42751
			[ReadOnly]
			public BufferTypeHandle<Employee> __Game_Companies_Employee_RO_BufferTypeHandle;

			// Token: 0x0400A700 RID: 42752
			[ReadOnly]
			public ComponentTypeHandle<PropertyRenter> __Game_Buildings_PropertyRenter_RO_ComponentTypeHandle;

			// Token: 0x0400A701 RID: 42753
			public SharedComponentTypeHandle<UpdateFrame> __Game_Simulation_UpdateFrame_SharedComponentTypeHandle;

			// Token: 0x0400A702 RID: 42754
			public ComponentTypeHandle<TaxPayer> __Game_Agents_TaxPayer_RW_ComponentTypeHandle;

			// Token: 0x0400A703 RID: 42755
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> __Game_Prefabs_IndustrialProcessData_RO_ComponentLookup;

			// Token: 0x0400A704 RID: 42756
			[ReadOnly]
			public ComponentLookup<StorageLimitData> __Game_Companies_StorageLimitData_RO_ComponentLookup;

			// Token: 0x0400A705 RID: 42757
			public BufferLookup<Efficiency> __Game_Buildings_Efficiency_RW_BufferLookup;

			// Token: 0x0400A706 RID: 42758
			[ReadOnly]
			public ComponentLookup<WorkplaceData> __Game_Prefabs_WorkplaceData_RO_ComponentLookup;

			// Token: 0x0400A707 RID: 42759
			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> __Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup;

			// Token: 0x0400A708 RID: 42760
			[ReadOnly]
			public ComponentLookup<Attached> __Game_Objects_Attached_RO_ComponentLookup;

			// Token: 0x0400A709 RID: 42761
			[ReadOnly]
			public BufferLookup<Game.Areas.SubArea> __Game_Areas_SubArea_RO_BufferLookup;

			// Token: 0x0400A70A RID: 42762
			[ReadOnly]
			public BufferLookup<InstalledUpgrade> __Game_Buildings_InstalledUpgrade_RO_BufferLookup;

			// Token: 0x0400A70B RID: 42763
			[ReadOnly]
			public BufferLookup<CityModifier> __Game_City_CityModifier_RO_BufferLookup;

			// Token: 0x0400A70C RID: 42764
			[ReadOnly]
			public ComponentLookup<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentLookup;

			// Token: 0x0400A70D RID: 42765
			[ReadOnly]
			public ComponentLookup<ExtractorAreaData> __Game_Prefabs_ExtractorAreaData_RO_ComponentLookup;

			// Token: 0x0400A70E RID: 42766
			[ReadOnly]
			public ComponentLookup<Citizen> __Game_Citizens_Citizen_RO_ComponentLookup;

			// Token: 0x0400A70F RID: 42767
			[ReadOnly]
			public BufferLookup<SubRoute> __Game_Routes_SubRoute_RO_BufferLookup;

			// Token: 0x0400A710 RID: 42768
			[ReadOnly]
			public BufferLookup<RouteWaypoint> __Game_Routes_RouteWaypoint_RO_BufferLookup;

			// Token: 0x0400A711 RID: 42769
			[ReadOnly]
			public ComponentLookup<Connected> __Game_Routes_Connected_RO_ComponentLookup;

			// Token: 0x0400A712 RID: 42770
			[ReadOnly]
			public ComponentLookup<Route> __Game_Routes_Route_RO_ComponentLookup;

			// Token: 0x0400A713 RID: 42771
			[ReadOnly]
			public ComponentLookup<Owner> __Game_Common_Owner_RO_ComponentLookup;

			// Token: 0x0400A714 RID: 42772
			[ReadOnly]
			public ComponentLookup<ExtractorFacilityData> __Game_Prefabs_ExtractorFacilityData_RO_ComponentLookup;

			// Token: 0x0400A715 RID: 42773
			[ReadOnly]
			public ComponentLookup<Game.Buildings.ServiceUpgrade> __Game_Buildings_ServiceUpgrade_RO_ComponentLookup;

			// Token: 0x0400A716 RID: 42774
			[ReadOnly]
			public ComponentLookup<Edge> __Game_Net_Edge_RO_ComponentLookup;

			// Token: 0x0400A717 RID: 42775
			[ReadOnly]
			public ComponentLookup<PlaceableObjectData> __Game_Prefabs_PlaceableObjectData_RO_ComponentLookup;

			// Token: 0x0400A718 RID: 42776
			public ComponentLookup<Game.Net.ResourceConnection> __Game_Net_ResourceConnection_RW_ComponentLookup;

			// Token: 0x0400A719 RID: 42777
			[ReadOnly]
			public BufferLookup<Game.Net.SubNet> __Game_Net_SubNet_RO_BufferLookup;

			// Token: 0x0400A71A RID: 42778
			[ReadOnly]
			public ComponentLookup<ResourceData> __Game_Prefabs_ResourceData_RO_ComponentLookup;
		}
	}
}

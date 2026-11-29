using System;
using System.Runtime.CompilerServices;
using Game.Buildings;
using Game.Citizens;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Notifications;
using Game.Objects;
using Game.Pathfind;
using Game.Prefabs;
using Game.Vehicles;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Entities.Internal;
using Unity.Mathematics;
using UnityEngine.Scripting;
using Game;
using Game.Simulation;
using BitulaMod.SmallCity;

namespace BitulaMod.Override
{
	// Token: 0x020015A4 RID: 5540
	public partial class BuyingCompanySystem : GameSystemBase
	{
		// Token: 0x06006A8F RID: 27279 RVA: 0x0039C46F File Offset: 0x0039A66F
		public override int GetUpdateInterval(SystemUpdatePhase phase)
		{
			return 256;
		}

		// Token: 0x06006A90 RID: 27280 RVA: 0x0039C478 File Offset: 0x0039A678
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_ResourceSystem = base.World.GetOrCreateSystemManaged<ResourceSystem>();
			this.m_VehicleCapacitySystem = base.World.GetOrCreateSystemManaged<VehicleCapacitySystem>();
			this.m_EndFrameBarrier = base.World.GetOrCreateSystemManaged<EndFrameBarrier>();
			this.m_IconCommandSystem = base.World.GetOrCreateSystemManaged<IconCommandSystem>();
			this.m_CompanyGroup = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadOnly<BuyingCompany>(),
				ComponentType.ReadWrite<Resources>(),
				ComponentType.ReadWrite<OwnedVehicle>(),
				ComponentType.ReadOnly<PropertyRenter>(),
				ComponentType.ReadOnly<PrefabRef>(),
				ComponentType.ReadOnly<TradeCost>(),
				ComponentType.ReadWrite<CompanyNotifications>(),
				ComponentType.ReadWrite<TripNeeded>(),
				ComponentType.Exclude<ResourceBuyer>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.ReadOnly<UpdateFrame>()
			});
			this.m_CompanyNotificationParameterQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<CompanyNotificationParameterData>() });
			base.RequireForUpdate(this.m_CompanyGroup);
			base.RequireForUpdate(this.m_CompanyNotificationParameterQuery);
		}

		// Token: 0x06006A91 RID: 27281 RVA: 0x0039C5B0 File Offset: 0x0039A7B0
		[Preserve]
		protected override void OnUpdate()
		{
			uint updateFrameWithInterval = SimulationUtils.GetUpdateFrameWithInterval(this.m_SimulationSystem.frameIndex, (uint)this.GetUpdateInterval(SystemUpdatePhase.GameSimulation), 16);
			BuyingCompanySystem.CompanyBuyJob companyBuyJob = default(BuyingCompanySystem.CompanyBuyJob);
			companyBuyJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			companyBuyJob.m_ResourceBufType = InternalCompilerInterface.GetBufferTypeHandle<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RO_BufferTypeHandle, ref base.CheckedStateRef);
			companyBuyJob.m_PrefabType = InternalCompilerInterface.GetComponentTypeHandle<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			companyBuyJob.m_VehicleBufType = InternalCompilerInterface.GetBufferTypeHandle<OwnedVehicle>(ref this.__TypeHandle.__Game_Vehicles_OwnedVehicle_RO_BufferTypeHandle, ref base.CheckedStateRef);
			companyBuyJob.m_TripNeededBufType = InternalCompilerInterface.GetBufferTypeHandle<TripNeeded>(ref this.__TypeHandle.__Game_Citizens_TripNeeded_RO_BufferTypeHandle, ref base.CheckedStateRef);
			companyBuyJob.m_TradeCostBufType = InternalCompilerInterface.GetBufferTypeHandle<TradeCost>(ref this.__TypeHandle.__Game_Companies_TradeCost_RO_BufferTypeHandle, ref base.CheckedStateRef);
			companyBuyJob.m_PropertyRenterType = InternalCompilerInterface.GetComponentTypeHandle<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			companyBuyJob.m_CompanyNotificationsType = InternalCompilerInterface.GetComponentTypeHandle<CompanyNotifications>(ref this.__TypeHandle.__Game_Companies_CompanyNotifications_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			companyBuyJob.m_UpdateFrameType = InternalCompilerInterface.GetSharedComponentTypeHandle<UpdateFrame>(ref this.__TypeHandle.__Game_Simulation_UpdateFrame_SharedComponentTypeHandle, ref base.CheckedStateRef);
			companyBuyJob.m_IndustrialProcessDatas = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup, ref base.CheckedStateRef);
			companyBuyJob.m_PropertyRenters = InternalCompilerInterface.GetComponentLookup<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentLookup, ref base.CheckedStateRef);
			companyBuyJob.m_StorageLimits = InternalCompilerInterface.GetComponentLookup<StorageLimitData>(ref this.__TypeHandle.__Game_Companies_StorageLimitData_RO_ComponentLookup, ref base.CheckedStateRef);
			companyBuyJob.m_Trucks = InternalCompilerInterface.GetComponentLookup<Game.Vehicles.DeliveryTruck>(ref this.__TypeHandle.__Game_Vehicles_DeliveryTruck_RO_ComponentLookup, ref base.CheckedStateRef);
			companyBuyJob.m_Transforms = InternalCompilerInterface.GetComponentLookup<Transform>(ref this.__TypeHandle.__Game_Objects_Transform_RO_ComponentLookup, ref base.CheckedStateRef);
			companyBuyJob.m_Layouts = InternalCompilerInterface.GetBufferLookup<LayoutElement>(ref this.__TypeHandle.__Game_Vehicles_LayoutElement_RO_BufferLookup, ref base.CheckedStateRef);
			companyBuyJob.m_ResourcePrefabs = this.m_ResourceSystem.GetPrefabs();
			companyBuyJob.m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef);
			companyBuyJob.m_CompanyNotificationParameters = this.m_CompanyNotificationParameterQuery.GetSingleton<CompanyNotificationParameterData>();
			companyBuyJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter();
			companyBuyJob.m_DeliveryTruckSelectData = this.m_VehicleCapacitySystem.GetDeliveryTruckSelectData();
			companyBuyJob.m_UpdateFrameIndex = updateFrameWithInterval;
			companyBuyJob.m_IconCommandBuffer = this.m_IconCommandSystem.CreateCommandBuffer();
			companyBuyJob.m_RandomSeed = RandomSeed.Next();
            companyBuyJob.m_SmallCityCompany = SmallCity<SCCompany>.Create(ref base.CheckedStateRef);
            BuyingCompanySystem.CompanyBuyJob companyBuyJob2 = companyBuyJob;
			base.Dependency = companyBuyJob2.ScheduleParallel(this.m_CompanyGroup, base.Dependency);
			this.m_ResourceSystem.AddPrefabsReader(base.Dependency);
			this.m_EndFrameBarrier.AddJobHandleForProducer(base.Dependency);
			this.m_IconCommandSystem.AddCommandBufferWriter(base.Dependency);
		}

		// Token: 0x06006A92 RID: 27282 RVA: 0x0039C874 File Offset: 0x0039AA74
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			entityQueryBuilder.Dispose();
		}

		// Token: 0x06006A93 RID: 27283 RVA: 0x0039C895 File Offset: 0x0039AA95
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x06006A94 RID: 27284 RVA: 0x00006FBB File Offset: 0x000051BB
		[Preserve]
		public BuyingCompanySystem()
		{
		}

		// Token: 0x04009AF8 RID: 39672
		private static readonly float kNotificationCostLimit = 5f;

		// Token: 0x04009AF9 RID: 39673
		//private static readonly int kResourceLowStockAmount = 4000;

		// Token: 0x04009AFA RID: 39674
		private static readonly int kResourceMinimumRequestAmount = 2000;

		// Token: 0x04009AFB RID: 39675
		private SimulationSystem m_SimulationSystem;

		// Token: 0x04009AFC RID: 39676
		private ResourceSystem m_ResourceSystem;

		// Token: 0x04009AFD RID: 39677
		private VehicleCapacitySystem m_VehicleCapacitySystem;

		// Token: 0x04009AFE RID: 39678
		private EndFrameBarrier m_EndFrameBarrier;

		// Token: 0x04009AFF RID: 39679
		private IconCommandSystem m_IconCommandSystem;

		// Token: 0x04009B00 RID: 39680
		private EntityQuery m_CompanyNotificationParameterQuery;

		// Token: 0x04009B01 RID: 39681
		private EntityQuery m_CompanyGroup;

		// Token: 0x04009B02 RID: 39682
		private BuyingCompanySystem.TypeHandle __TypeHandle;

		// Token: 0x020015A5 RID: 5541
		[BurstCompile]
		private struct CompanyBuyJob : IJobChunk
		{
            // Token: 0x06006A96 RID: 27286 RVA: 0x0039C8DC File Offset: 0x0039AADC
            public SmallCity<SCCompany> m_SmallCityCompany;
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				if (chunk.GetSharedComponent<UpdateFrame>(this.m_UpdateFrameType).m_Index != this.m_UpdateFrameIndex)
				{
					return;
				}
				Unity.Mathematics.Random random = this.m_RandomSeed.GetRandom(unfilteredChunkIndex);
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				BufferAccessor<OwnedVehicle> bufferAccessor = chunk.GetBufferAccessor<OwnedVehicle>(ref this.m_VehicleBufType);
				BufferAccessor<TripNeeded> bufferAccessor2 = chunk.GetBufferAccessor<TripNeeded>(ref this.m_TripNeededBufType);
				BufferAccessor<Resources> bufferAccessor3 = chunk.GetBufferAccessor<Resources>(ref this.m_ResourceBufType);
				NativeArray<PrefabRef> nativeArray2 = chunk.GetNativeArray<PrefabRef>(ref this.m_PrefabType);
				BufferAccessor<TradeCost> bufferAccessor4 = chunk.GetBufferAccessor<TradeCost>(ref this.m_TradeCostBufType);
				NativeArray<CompanyNotifications> nativeArray3 = chunk.GetNativeArray<CompanyNotifications>(ref this.m_CompanyNotificationsType);
				NativeArray<PropertyRenter> nativeArray4 = chunk.GetNativeArray<PropertyRenter>(ref this.m_PropertyRenterType);
				for (int i = 0; i < nativeArray.Length; i++)
				{
					Entity entity = nativeArray[i];
					CompanyNotifications companyNotifications = nativeArray3[i];
					DynamicBuffer<OwnedVehicle> dynamicBuffer = bufferAccessor[i];
					DynamicBuffer<TradeCost> dynamicBuffer2 = bufferAccessor4[i];
					DynamicBuffer<Resources> dynamicBuffer3 = bufferAccessor3[i];
					DynamicBuffer<TripNeeded> dynamicBuffer4 = bufferAccessor2[i];
                    m_SmallCityCompany.Get().ClampStorage(entity, dynamicBuffer3, m_ResourcePrefabs, ref m_ResourceDatas);
                    int num = int.MaxValue;
					Entity prefab = nativeArray2[i].m_Prefab;
					if (this.m_StorageLimits.HasComponent(prefab))
					{
						num = this.m_StorageLimits[prefab].m_Limit;
					}
                    m_SmallCityCompany.Get().AdjustStorage(entity, ref num, out int lowStockAmount, out int minimumRequestAmount);
                    IndustrialProcessData industrialProcessData = this.m_IndustrialProcessDatas[prefab];
					Entity entity2 = entity;
					if (nativeArray4.Length > 0)
					{
						entity2 = nativeArray4[i].m_Property;
					}
					Resource resource = Resource.NoResource;
					int num2 = 0;
					int num3 = num;
					bool flag = false;
					bool flag2 = industrialProcessData.m_Input2.m_Resource > Resource.NoResource;
					bool flag3 = !flag2 && (industrialProcessData.m_Output.m_Resource == industrialProcessData.m_Input1.m_Resource || this.m_ResourceDatas[this.m_ResourcePrefabs[industrialProcessData.m_Output.m_Resource]].m_Weight <= 0f);
					int num4 = num;
					int num5 = (flag2 ? 2 : 1);
					if (industrialProcessData.m_Output.m_Resource != industrialProcessData.m_Input1.m_Resource && this.m_ResourceDatas[this.m_ResourcePrefabs[industrialProcessData.m_Output.m_Resource]].m_Weight > 0f)
					{
						num5++;
					}
					num4 /= num5;
					this.CalculateResourceNeeded(true, industrialProcessData.m_Input1.m_Resource, num4, ref resource, ref num2, ref num3, ref flag, dynamicBuffer2, dynamicBuffer3, dynamicBuffer, dynamicBuffer4, lowStockAmount);
					if (flag2)
					{
						this.CalculateResourceNeeded(true, industrialProcessData.m_Input2.m_Resource, num4, ref resource, ref num2, ref num3, ref flag, dynamicBuffer2, dynamicBuffer3, dynamicBuffer, dynamicBuffer4, lowStockAmount);
					}
					if (industrialProcessData.m_Output.m_Resource != industrialProcessData.m_Input1.m_Resource)
					{
						this.CalculateResourceNeeded(false, industrialProcessData.m_Output.m_Resource, num4, ref resource, ref num2, ref num3, ref flag, dynamicBuffer2, dynamicBuffer3, dynamicBuffer, dynamicBuffer4, lowStockAmount);
					}
					if (companyNotifications.m_NoInputEntity == default(Entity) && flag)
					{
						this.m_IconCommandBuffer.Add(entity2, this.m_CompanyNotificationParameters.m_NoInputsNotificationPrefab, IconPriority.Problem, IconClusterLayer.Default, (IconFlags)0, default(Entity), false, false, false, 0f);
						companyNotifications.m_NoInputEntity = entity2;
						nativeArray3[i] = companyNotifications;
					}
					else if (companyNotifications.m_NoInputEntity != default(Entity))
					{
						if (!flag)
						{
							this.m_IconCommandBuffer.Remove(companyNotifications.m_NoInputEntity, this.m_CompanyNotificationParameters.m_NoInputsNotificationPrefab, default(Entity), (IconFlags)0);
							companyNotifications.m_NoInputEntity = Entity.Null;
							nativeArray3[i] = companyNotifications;
						}
						else if (entity2 != companyNotifications.m_NoInputEntity)
						{
							this.m_IconCommandBuffer.Remove(companyNotifications.m_NoInputEntity, this.m_CompanyNotificationParameters.m_NoInputsNotificationPrefab, default(Entity), (IconFlags)0);
							this.m_IconCommandBuffer.Add(entity2, this.m_CompanyNotificationParameters.m_NoInputsNotificationPrefab, IconPriority.Problem, IconClusterLayer.Default, (IconFlags)0, default(Entity), false, false, false, 0f);
							companyNotifications.m_NoInputEntity = entity2;
							nativeArray3[i] = companyNotifications;
						}
					}
					if (resource != Resource.NoResource)
					{
						int num6;
						int num7;
						this.m_DeliveryTruckSelectData.GetCapacityRange(resource, out num6, out num7);
						int num8 = BuyingCompanySystem.kResourceMinimumRequestAmount;
						DeliveryTruckSelectItem deliveryTruckSelectItem = default(DeliveryTruckSelectItem);
						if (this.m_ResourceDatas[this.m_ResourcePrefabs[resource]].m_Weight > 0f)
						{
							int num9;
							if (flag2)
							{
								num9 = num / 3;
							}
							else
							{
								num9 = (flag3 ? num : (num / 2));
							}
							num8 = math.min(num9 - num2, math.min(num3, num7));
							if (num8 <= minimumRequestAmount)
							{
								goto IL_0529;
							}
							this.m_DeliveryTruckSelectData.TrySelectItem(ref random, resource, num8, out deliveryTruckSelectItem);
						}
						else
						{
							deliveryTruckSelectItem.m_Capacity = num8;
						}
						if (this.m_PropertyRenters.HasComponent(entity))
						{
							Entity property = this.m_PropertyRenters[entity].m_Property;
							if (this.m_Transforms.HasComponent(property))
							{
								ResourceBuyer resourceBuyer = new ResourceBuyer
								{
									m_Payer = entity,
									m_AmountNeeded = math.min(num8, deliveryTruckSelectItem.m_Capacity),
									m_Flags = (SetupTargetFlags.Industrial | SetupTargetFlags.Import),
									m_Location = this.m_Transforms[property].m_Position,
									m_ResourceNeeded = resource
								};
								this.m_CommandBuffer.AddComponent<ResourceBuyer>(unfilteredChunkIndex, entity, resourceBuyer);
							}
						}
					}
					IL_0529:;
				}
			}

			// Token: 0x06006A97 RID: 27287 RVA: 0x0039CE28 File Offset: 0x0039B028
			private void CalculateResourceNeeded(bool isInput, Resource resource, int maxCapacity, ref Resource needResource, ref int needResourceLeft, ref int storageLeft, ref bool expensive, DynamicBuffer<TradeCost> tradeCosts, DynamicBuffer<Resources> resourceBuffers, DynamicBuffer<OwnedVehicle> vehicles, DynamicBuffer<TripNeeded> trips, int lowStockAmount)
			{
				int num = EconomyUtils.GetResources(resource, resourceBuffers);
				if (isInput)
				{
					if (EconomyUtils.GetTradeCost(resource, tradeCosts).m_BuyCost > BuyingCompanySystem.kNotificationCostLimit)
					{
						expensive = true;
					}
					for (int i = 0; i < vehicles.Length; i++)
					{
						Entity vehicle = vehicles[i].m_Vehicle;
						num += VehicleUtils.GetBuyingTrucksLoad(vehicle, resource, ref this.m_Trucks, ref this.m_Layouts);
					}
					for (int j = 0; j < trips.Length; j++)
					{
						TripNeeded tripNeeded = trips[j];
						if (tripNeeded.m_Purpose == Purpose.Shopping && tripNeeded.m_Resource == resource)
						{
							num += tripNeeded.m_Data;
						}
					}
                    int num2 = (int)math.max((float)lowStockAmount, (float)maxCapacity * 0.25f);
                    if (needResource == Resource.NoResource && num < num2)
					{
						needResource = resource;
						needResourceLeft = num;
					}
				}
				if (EconomyUtils.IsResourceHasWeight(resource, this.m_ResourcePrefabs, ref this.m_ResourceDatas))
				{
					storageLeft -= num;
				}
			}

			// Token: 0x06006A98 RID: 27288 RVA: 0x0039CF13 File Offset: 0x0039B113
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x04009B03 RID: 39683
			[ReadOnly]
			public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

			// Token: 0x04009B04 RID: 39684
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x04009B05 RID: 39685
			[ReadOnly]
			public BufferTypeHandle<OwnedVehicle> m_VehicleBufType;

			// Token: 0x04009B06 RID: 39686			
			public BufferTypeHandle<Resources> m_ResourceBufType;

			// Token: 0x04009B07 RID: 39687
			[ReadOnly]
			public BufferTypeHandle<TripNeeded> m_TripNeededBufType;

			// Token: 0x04009B08 RID: 39688
			[ReadOnly]
			public BufferTypeHandle<TradeCost> m_TradeCostBufType;

			// Token: 0x04009B09 RID: 39689
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> m_PrefabType;

			// Token: 0x04009B0A RID: 39690
			[ReadOnly]
			public ComponentTypeHandle<PropertyRenter> m_PropertyRenterType;

			// Token: 0x04009B0B RID: 39691
			public ComponentTypeHandle<CompanyNotifications> m_CompanyNotificationsType;

			// Token: 0x04009B0C RID: 39692
			[ReadOnly]
			public ComponentLookup<StorageLimitData> m_StorageLimits;

			// Token: 0x04009B0D RID: 39693
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> m_IndustrialProcessDatas;

			// Token: 0x04009B0E RID: 39694
			[ReadOnly]
			public ComponentLookup<Game.Vehicles.DeliveryTruck> m_Trucks;

			// Token: 0x04009B0F RID: 39695
			[ReadOnly]
			public ComponentLookup<PropertyRenter> m_PropertyRenters;

			// Token: 0x04009B10 RID: 39696
			[ReadOnly]
			public ComponentLookup<Transform> m_Transforms;

			// Token: 0x04009B11 RID: 39697
			[ReadOnly]
			public ComponentLookup<ResourceData> m_ResourceDatas;

			// Token: 0x04009B12 RID: 39698
			[ReadOnly]
			public BufferLookup<LayoutElement> m_Layouts;

			// Token: 0x04009B13 RID: 39699
			[ReadOnly]
			public DeliveryTruckSelectData m_DeliveryTruckSelectData;

			// Token: 0x04009B14 RID: 39700
			[ReadOnly]
			public ResourcePrefabs m_ResourcePrefabs;

			// Token: 0x04009B15 RID: 39701
			[ReadOnly]
			public uint m_UpdateFrameIndex;

			// Token: 0x04009B16 RID: 39702
			[ReadOnly]
			public CompanyNotificationParameterData m_CompanyNotificationParameters;

			// Token: 0x04009B17 RID: 39703
			[ReadOnly]
			public RandomSeed m_RandomSeed;

			// Token: 0x04009B18 RID: 39704
			public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

			// Token: 0x04009B19 RID: 39705
			public IconCommandBuffer m_IconCommandBuffer;
		}

		// Token: 0x020015A6 RID: 5542
		private struct TypeHandle
		{
			// Token: 0x06006A99 RID: 27289 RVA: 0x0039CF20 File Offset: 0x0039B120
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Economy_Resources_RO_BufferTypeHandle = state.GetBufferTypeHandle<Resources>(false);
				this.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle = state.GetComponentTypeHandle<PrefabRef>(true);
				this.__Game_Vehicles_OwnedVehicle_RO_BufferTypeHandle = state.GetBufferTypeHandle<OwnedVehicle>(true);
				this.__Game_Citizens_TripNeeded_RO_BufferTypeHandle = state.GetBufferTypeHandle<TripNeeded>(true);
				this.__Game_Companies_TradeCost_RO_BufferTypeHandle = state.GetBufferTypeHandle<TradeCost>(true);
				this.__Game_Buildings_PropertyRenter_RO_ComponentTypeHandle = state.GetComponentTypeHandle<PropertyRenter>(true);
				this.__Game_Companies_CompanyNotifications_RW_ComponentTypeHandle = state.GetComponentTypeHandle<CompanyNotifications>(false);
				this.__Game_Simulation_UpdateFrame_SharedComponentTypeHandle = state.GetSharedComponentTypeHandle<UpdateFrame>();
				this.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup = state.GetComponentLookup<IndustrialProcessData>(true);
				this.__Game_Buildings_PropertyRenter_RO_ComponentLookup = state.GetComponentLookup<PropertyRenter>(true);
				this.__Game_Companies_StorageLimitData_RO_ComponentLookup = state.GetComponentLookup<StorageLimitData>(true);
				this.__Game_Vehicles_DeliveryTruck_RO_ComponentLookup = state.GetComponentLookup<Game.Vehicles.DeliveryTruck>(true);
				this.__Game_Objects_Transform_RO_ComponentLookup = state.GetComponentLookup<Transform>(true);
				this.__Game_Vehicles_LayoutElement_RO_BufferLookup = state.GetBufferLookup<LayoutElement>(true);
				this.__Game_Prefabs_ResourceData_RO_ComponentLookup = state.GetComponentLookup<ResourceData>(true);
			}

			// Token: 0x04009B1A RID: 39706
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			// Token: 0x04009B1B RID: 39707
			public BufferTypeHandle<Resources> __Game_Economy_Resources_RO_BufferTypeHandle;

			// Token: 0x04009B1C RID: 39708
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentTypeHandle;

			// Token: 0x04009B1D RID: 39709
			[ReadOnly]
			public BufferTypeHandle<OwnedVehicle> __Game_Vehicles_OwnedVehicle_RO_BufferTypeHandle;

			// Token: 0x04009B1E RID: 39710
			[ReadOnly]
			public BufferTypeHandle<TripNeeded> __Game_Citizens_TripNeeded_RO_BufferTypeHandle;

			// Token: 0x04009B1F RID: 39711
			[ReadOnly]
			public BufferTypeHandle<TradeCost> __Game_Companies_TradeCost_RO_BufferTypeHandle;

			// Token: 0x04009B20 RID: 39712
			[ReadOnly]
			public ComponentTypeHandle<PropertyRenter> __Game_Buildings_PropertyRenter_RO_ComponentTypeHandle;

			// Token: 0x04009B21 RID: 39713
			public ComponentTypeHandle<CompanyNotifications> __Game_Companies_CompanyNotifications_RW_ComponentTypeHandle;

			// Token: 0x04009B22 RID: 39714
			public SharedComponentTypeHandle<UpdateFrame> __Game_Simulation_UpdateFrame_SharedComponentTypeHandle;

			// Token: 0x04009B23 RID: 39715
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> __Game_Prefabs_IndustrialProcessData_RO_ComponentLookup;

			// Token: 0x04009B24 RID: 39716
			[ReadOnly]
			public ComponentLookup<PropertyRenter> __Game_Buildings_PropertyRenter_RO_ComponentLookup;

			// Token: 0x04009B25 RID: 39717
			[ReadOnly]
			public ComponentLookup<StorageLimitData> __Game_Companies_StorageLimitData_RO_ComponentLookup;

			// Token: 0x04009B26 RID: 39718
			[ReadOnly]
			public ComponentLookup<Game.Vehicles.DeliveryTruck> __Game_Vehicles_DeliveryTruck_RO_ComponentLookup;

			// Token: 0x04009B27 RID: 39719
			[ReadOnly]
			public ComponentLookup<Transform> __Game_Objects_Transform_RO_ComponentLookup;

			// Token: 0x04009B28 RID: 39720
			[ReadOnly]
			public BufferLookup<LayoutElement> __Game_Vehicles_LayoutElement_RO_BufferLookup;

			// Token: 0x04009B29 RID: 39721
			[ReadOnly]
			public ComponentLookup<ResourceData> __Game_Prefabs_ResourceData_RO_ComponentLookup;
		}
	}
}

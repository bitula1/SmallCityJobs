using System;
using System.Runtime.CompilerServices;
using Colossal.Collections;
using Game.Buildings;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Net;
using Game.Objects;
using Game.Pathfind;
using Game.Prefabs;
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
using BitulaMod.SmallCity;
using BitulaMod.Components;
using BitulaMod.Config;

namespace BitulaMode.Override
{
	// Token: 0x02001A62 RID: 6754
	public partial class DeliveryTruckAISystem : GameSystemBase
	{
		// Token: 0x06007D3B RID: 32059 RVA: 0x0048082C File Offset: 0x0047EA2C
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_EndFrameBarrier = base.World.GetOrCreateSystemManaged<EndFrameBarrier>();
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_PathfindSetupSystem = base.World.GetOrCreateSystemManaged<PathfindSetupSystem>();
			this.m_Actions = base.World.GetOrCreateSystemManaged<DeliveryTruckAISystem.Actions>();
			this.m_HandleRequestArchetype = base.EntityManager.CreateArchetype(new ComponentType[]
			{
				ComponentType.ReadWrite<HandleRequest>(),
				ComponentType.ReadWrite<Game.Common.Event>()
			});
			this.m_DeliveryTruckQuery = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadWrite<Game.Vehicles.DeliveryTruck>(),
				ComponentType.ReadOnly<CarCurrentLane>(),
				ComponentType.ReadOnly<UpdateFrame>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>(),
				ComponentType.Exclude<TripSource>(),
				ComponentType.Exclude<OutOfControl>()
			});
		}

		// Token: 0x06007D3C RID: 32060 RVA: 0x0048091C File Offset: 0x0047EB1C
		[Preserve]
		protected override void OnUpdate()
		{
			uint num = this.m_SimulationSystem.frameIndex % 16U;
			this.m_DeliveryTruckQuery.ResetFilter();
			this.m_DeliveryTruckQuery.SetSharedComponentFilter<UpdateFrame>(new UpdateFrame(num));
			this.m_Actions.m_DeliveredQueue = new NativeQueue<DeliveryTruckAISystem.DeliveredStack>(Allocator.TempJob);
			this.m_Actions.m_RemoveGuestVehicleQueue = new NativeQueue<DeliveryTruckAISystem.RemoveGuestVehicle>(Allocator.TempJob);
			DeliveryTruckAISystem.DeliveryTruckTickJob deliveryTruckTickJob = default(DeliveryTruckAISystem.DeliveryTruckTickJob);
			deliveryTruckTickJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_OwnerType = InternalCompilerInterface.GetComponentTypeHandle<Owner>(ref this.__TypeHandle.__Game_Common_Owner_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_UnspawnedType = InternalCompilerInterface.GetComponentTypeHandle<Unspawned>(ref this.__TypeHandle.__Game_Objects_Unspawned_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_PrefabRefType = InternalCompilerInterface.GetComponentTypeHandle<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_PathInformationType = InternalCompilerInterface.GetComponentTypeHandle<PathInformation>(ref this.__TypeHandle.__Game_Pathfind_PathInformation_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_LayoutElementType = InternalCompilerInterface.GetBufferTypeHandle<LayoutElement>(ref this.__TypeHandle.__Game_Vehicles_LayoutElement_RO_BufferTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_CarType = InternalCompilerInterface.GetComponentTypeHandle<Car>(ref this.__TypeHandle.__Game_Vehicles_Car_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_CurrentLaneType = InternalCompilerInterface.GetComponentTypeHandle<CarCurrentLane>(ref this.__TypeHandle.__Game_Vehicles_CarCurrentLane_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_TargetType = InternalCompilerInterface.GetComponentTypeHandle<Target>(ref this.__TypeHandle.__Game_Common_Target_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_PathOwnerType = InternalCompilerInterface.GetComponentTypeHandle<PathOwner>(ref this.__TypeHandle.__Game_Pathfind_PathOwner_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_CarNavigationLaneType = InternalCompilerInterface.GetBufferTypeHandle<CarNavigationLane>(ref this.__TypeHandle.__Game_Vehicles_CarNavigationLane_RW_BufferTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_ServiceDispatchType = InternalCompilerInterface.GetBufferTypeHandle<ServiceDispatch>(ref this.__TypeHandle.__Game_Simulation_ServiceDispatch_RW_BufferTypeHandle, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_OwnerData = InternalCompilerInterface.GetComponentLookup<Owner>(ref this.__TypeHandle.__Game_Common_Owner_RO_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_QuantityData = InternalCompilerInterface.GetComponentLookup<Quantity>(ref this.__TypeHandle.__Game_Objects_Quantity_RO_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_SlaveLaneData = InternalCompilerInterface.GetComponentLookup<SlaveLane>(ref this.__TypeHandle.__Game_Net_SlaveLane_RO_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_PrefabCarData = InternalCompilerInterface.GetComponentLookup<CarData>(ref this.__TypeHandle.__Game_Prefabs_CarData_RO_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_PrefabRefData = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_PropertyData = InternalCompilerInterface.GetComponentLookup<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_GoodsDeliveryRequests = InternalCompilerInterface.GetComponentLookup<GoodsDeliveryRequest>(ref this.__TypeHandle.__Game_Simulation_GoodsDeliveryRequest_RO_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_GoodsDeliveryVehicles = InternalCompilerInterface.GetComponentLookup<GoodsDeliveryVehicle>(ref this.__TypeHandle.__Game_Vehicles_GoodsDeliveryVehicle_RO_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_PathInformations = InternalCompilerInterface.GetComponentLookup<PathInformation>(ref this.__TypeHandle.__Game_Pathfind_PathInformation_RO_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_SubObjects = InternalCompilerInterface.GetBufferLookup<Game.Objects.SubObject>(ref this.__TypeHandle.__Game_Objects_SubObject_RO_BufferLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_SubLanes = InternalCompilerInterface.GetBufferLookup<Game.Net.SubLane>(ref this.__TypeHandle.__Game_Net_SubLane_RO_BufferLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_ResourceNeedingBufs = InternalCompilerInterface.GetBufferLookup<ResourceNeeding>(ref this.__TypeHandle.__Game_Buildings_ResourceNeeding_RO_BufferLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_DeliveryTruckData = InternalCompilerInterface.GetComponentLookup<Game.Vehicles.DeliveryTruck>(ref this.__TypeHandle.__Game_Vehicles_DeliveryTruck_RW_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_ReturnLoadData = InternalCompilerInterface.GetComponentLookup<ReturnLoad>(ref this.__TypeHandle.__Game_Vehicles_ReturnLoad_RW_ComponentLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_PathElements = InternalCompilerInterface.GetBufferLookup<PathElement>(ref this.__TypeHandle.__Game_Pathfind_PathElement_RW_BufferLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_EntityLookup = InternalCompilerInterface.GetEntityStorageInfoLookup(ref this.__TypeHandle.__EntityStorageInfoLookup, ref base.CheckedStateRef);
			deliveryTruckTickJob.m_HandleRequestArchetype = this.m_HandleRequestArchetype;
			deliveryTruckTickJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter();
			deliveryTruckTickJob.m_PathfindQueue = this.m_PathfindSetupSystem.GetQueue(this, 64, 0).AsParallelWriter();
			deliveryTruckTickJob.m_DeliveredQueue = this.m_Actions.m_DeliveredQueue.AsParallelWriter();
			deliveryTruckTickJob.m_RemoveGuestVehicleQueue = this.m_Actions.m_RemoveGuestVehicleQueue.AsParallelWriter();

			JobHandle jobHandle = deliveryTruckTickJob.ScheduleParallel(this.m_DeliveryTruckQuery, base.Dependency);
			this.m_PathfindSetupSystem.AddQueueWriter(jobHandle);
			this.m_EndFrameBarrier.AddJobHandleForProducer(jobHandle);
			this.m_Actions.m_Dependency = jobHandle;
			base.Dependency = jobHandle;
		}

		// Token: 0x06007D3D RID: 32061 RVA: 0x00480D68 File Offset: 0x0047EF68
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			entityQueryBuilder.Dispose();
		}

		// Token: 0x06007D3E RID: 32062 RVA: 0x00480D89 File Offset: 0x0047EF89
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x06007D3F RID: 32063 RVA: 0x00006FBB File Offset: 0x000051BB
		[Preserve]
		public DeliveryTruckAISystem()
		{
		}

		// Token: 0x0400CE7B RID: 52859
		private EndFrameBarrier m_EndFrameBarrier;

		// Token: 0x0400CE7C RID: 52860
		private SimulationSystem m_SimulationSystem;

		// Token: 0x0400CE7D RID: 52861
		private PathfindSetupSystem m_PathfindSetupSystem;

		// Token: 0x0400CE7E RID: 52862
		private DeliveryTruckAISystem.Actions m_Actions;

		// Token: 0x0400CE7F RID: 52863
		private EntityQuery m_DeliveryTruckQuery;

		// Token: 0x0400CE80 RID: 52864
		private EntityArchetype m_HandleRequestArchetype;

		// Token: 0x0400CE81 RID: 52865
		private DeliveryTruckAISystem.TypeHandle __TypeHandle;

		// Token: 0x02001A63 RID: 6755
		public struct DeliveredStack
		{
			// Token: 0x0400CE82 RID: 52866
			public Entity vehicle;

			// Token: 0x0400CE83 RID: 52867
			public Entity target;

			// Token: 0x0400CE84 RID: 52868
			public Entity location;

			// Token: 0x0400CE85 RID: 52869
			public Resource resource;

			// Token: 0x0400CE86 RID: 52870
			public int amount;

			// Token: 0x0400CE87 RID: 52871
			public Entity costPayer;

			// Token: 0x0400CE88 RID: 52872
			public float distance;

			// Token: 0x0400CE89 RID: 52873
			public bool storageTransfer;

			// Token: 0x0400CE8A RID: 52874
			public bool moneyRefund;

			// Token: 0x0400CE8B RID: 52875
			public bool buildingUpkeep;
		}

		// Token: 0x02001A64 RID: 6756
		public struct RemoveGuestVehicle
		{
			// Token: 0x0400CE8C RID: 52876
			public Entity m_Vehicle;

			// Token: 0x0400CE8D RID: 52877
			public Entity m_Target;
		}

		// Token: 0x02001A65 RID: 6757
		public partial class Actions : GameSystemBase
		{
			// Token: 0x06007D40 RID: 32064 RVA: 0x00480DB0 File Offset: 0x0047EFB0
			[Preserve]
			protected override void OnCreate()
			{
				base.OnCreate();
				this.m_ResourceSystem = base.World.GetOrCreateSystemManaged<ResourceSystem>();
				this.m_CityStatisticsSystem = base.World.GetOrCreateSystemManaged<CityStatisticsSystem>();
				this.m_EconomyParameterQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<EconomyParameterData>() });
			}

			// Token: 0x06007D41 RID: 32065 RVA: 0x00480E04 File Offset: 0x0047F004
			[Preserve]
			protected override void OnUpdate()
			{
				JobHandle jobHandle = JobHandle.CombineDependencies(base.Dependency, this.m_Dependency);
				JobHandle jobHandle3;
				JobHandle jobHandle2 = new DeliveryTruckAISystem.DeliverJob
				{
					m_DeliveredQueue = this.m_DeliveredQueue,
					m_RemoveGuestVehicleQueue = this.m_RemoveGuestVehicleQueue,
					m_Resources = InternalCompilerInterface.GetBufferLookup<Game.Economy.Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferLookup, ref base.CheckedStateRef),
					m_DeliveryTrucks = InternalCompilerInterface.GetComponentLookup<Game.Vehicles.DeliveryTruck>(ref this.__TypeHandle.__Game_Vehicles_DeliveryTruck_RW_ComponentLookup, ref base.CheckedStateRef),
					m_BuyingCompanies = InternalCompilerInterface.GetComponentLookup<BuyingCompany>(ref this.__TypeHandle.__Game_Companies_BuyingCompany_RW_ComponentLookup, ref base.CheckedStateRef),
					m_StorageCompanies = InternalCompilerInterface.GetComponentLookup<Game.Companies.StorageCompany>(ref this.__TypeHandle.__Game_Companies_StorageCompany_RW_ComponentLookup, ref base.CheckedStateRef),
					m_CargoTransportStationData = InternalCompilerInterface.GetComponentLookup<Game.Buildings.CargoTransportStation>(ref this.__TypeHandle.__Game_Buildings_CargoTransportStation_RW_ComponentLookup, ref base.CheckedStateRef),
					m_StorageTransferRequests = InternalCompilerInterface.GetBufferLookup<StorageTransferRequest>(ref this.__TypeHandle.__Game_Companies_StorageTransferRequest_RW_BufferLookup, ref base.CheckedStateRef),
					m_ResourceNeedingBufs = InternalCompilerInterface.GetBufferLookup<ResourceNeeding>(ref this.__TypeHandle.__Game_Buildings_ResourceNeeding_RW_BufferLookup, ref base.CheckedStateRef),
					m_CurrentTradingBufs = InternalCompilerInterface.GetBufferLookup<CurrentTrading>(ref this.__TypeHandle.__Game_Companies_CurrentTrading_RW_BufferLookup, ref base.CheckedStateRef),
					m_Companies = InternalCompilerInterface.GetComponentLookup<CompanyData>(ref this.__TypeHandle.__Game_Companies_CompanyData_RO_ComponentLookup, ref base.CheckedStateRef),
					m_Renters = InternalCompilerInterface.GetBufferLookup<Renter>(ref this.__TypeHandle.__Game_Buildings_Renter_RO_BufferLookup, ref base.CheckedStateRef),
					m_Owners = InternalCompilerInterface.GetComponentLookup<Owner>(ref this.__TypeHandle.__Game_Common_Owner_RO_ComponentLookup, ref base.CheckedStateRef),
					m_Controllers = InternalCompilerInterface.GetComponentLookup<Controller>(ref this.__TypeHandle.__Game_Vehicles_Controller_RO_ComponentLookup, ref base.CheckedStateRef),
					m_GuestVehicles = InternalCompilerInterface.GetBufferLookup<GuestVehicle>(ref this.__TypeHandle.__Game_Vehicles_GuestVehicle_RW_BufferLookup, ref base.CheckedStateRef),
					m_ResourcePrefabs = this.m_ResourceSystem.GetPrefabs(),
					m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef),
					m_StatisticsEventQueue = this.m_CityStatisticsSystem.GetStatisticsEventQueue(out jobHandle3).AsParallelWriter(),
					m_EconomyParameters = this.m_EconomyParameterQuery.GetSingleton<EconomyParameterData>(),
                    m_CompanyFinance = SmallCity<SCCompanyFinance>.Create(ref this.CheckedStateRef)
                }.Schedule(JobHandle.CombineDependencies(jobHandle, jobHandle3));
				this.m_DeliveredQueue.Dispose(jobHandle2);
				this.m_RemoveGuestVehicleQueue.Dispose(jobHandle2);
				this.m_ResourceSystem.AddPrefabsReader(jobHandle2);
				this.m_CityStatisticsSystem.AddWriter(jobHandle2);
				base.Dependency = jobHandle2;
			}

			// Token: 0x06007D42 RID: 32066 RVA: 0x00481064 File Offset: 0x0047F264
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			private void __AssignQueries(ref SystemState state)
			{
				EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
				entityQueryBuilder.Dispose();
			}

			// Token: 0x06007D43 RID: 32067 RVA: 0x00481085 File Offset: 0x0047F285
			protected override void OnCreateForCompiler()
			{
				base.OnCreateForCompiler();
				this.__AssignQueries(ref base.CheckedStateRef);
				this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
			}

			// Token: 0x06007D44 RID: 32068 RVA: 0x00006FBB File Offset: 0x000051BB
			[Preserve]
			public Actions()
			{
			}

			// Token: 0x0400CE8E RID: 52878
			private ResourceSystem m_ResourceSystem;

			// Token: 0x0400CE8F RID: 52879
			private CityStatisticsSystem m_CityStatisticsSystem;

			// Token: 0x0400CE90 RID: 52880
			private EntityQuery m_EconomyParameterQuery;

			// Token: 0x0400CE91 RID: 52881
			public JobHandle m_Dependency;

			// Token: 0x0400CE92 RID: 52882
			public NativeQueue<DeliveryTruckAISystem.DeliveredStack> m_DeliveredQueue;

			// Token: 0x0400CE93 RID: 52883
			public NativeQueue<DeliveryTruckAISystem.RemoveGuestVehicle> m_RemoveGuestVehicleQueue;

			// Token: 0x0400CE94 RID: 52884
			private DeliveryTruckAISystem.Actions.TypeHandle __TypeHandle;

			// Token: 0x02001A66 RID: 6758
			private struct TypeHandle
			{
				// Token: 0x06007D45 RID: 32069 RVA: 0x004810AC File Offset: 0x0047F2AC
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				public void __AssignHandles(ref SystemState state)
				{
					this.__Game_Economy_Resources_RW_BufferLookup = state.GetBufferLookup<Game.Economy.Resources>(false);
					this.__Game_Vehicles_DeliveryTruck_RW_ComponentLookup = state.GetComponentLookup<Game.Vehicles.DeliveryTruck>(false);
					this.__Game_Companies_BuyingCompany_RW_ComponentLookup = state.GetComponentLookup<BuyingCompany>(false);
					this.__Game_Companies_StorageCompany_RW_ComponentLookup = state.GetComponentLookup<Game.Companies.StorageCompany>(false);
					this.__Game_Buildings_CargoTransportStation_RW_ComponentLookup = state.GetComponentLookup<Game.Buildings.CargoTransportStation>(false);
					this.__Game_Companies_StorageTransferRequest_RW_BufferLookup = state.GetBufferLookup<StorageTransferRequest>(false);
					this.__Game_Buildings_ResourceNeeding_RW_BufferLookup = state.GetBufferLookup<ResourceNeeding>(false);
					this.__Game_Companies_CurrentTrading_RW_BufferLookup = state.GetBufferLookup<CurrentTrading>(false);
					this.__Game_Companies_CompanyData_RO_ComponentLookup = state.GetComponentLookup<CompanyData>(true);
					this.__Game_Buildings_Renter_RO_BufferLookup = state.GetBufferLookup<Renter>(true);
					this.__Game_Common_Owner_RO_ComponentLookup = state.GetComponentLookup<Owner>(true);
					this.__Game_Vehicles_Controller_RO_ComponentLookup = state.GetComponentLookup<Controller>(true);
					this.__Game_Vehicles_GuestVehicle_RW_BufferLookup = state.GetBufferLookup<GuestVehicle>(false);
					this.__Game_Prefabs_ResourceData_RO_ComponentLookup = state.GetComponentLookup<ResourceData>(true);
				}

				// Token: 0x0400CE95 RID: 52885
				public BufferLookup<Game.Economy.Resources> __Game_Economy_Resources_RW_BufferLookup;

				// Token: 0x0400CE96 RID: 52886
				public ComponentLookup<Game.Vehicles.DeliveryTruck> __Game_Vehicles_DeliveryTruck_RW_ComponentLookup;

				// Token: 0x0400CE97 RID: 52887
				public ComponentLookup<BuyingCompany> __Game_Companies_BuyingCompany_RW_ComponentLookup;

				// Token: 0x0400CE98 RID: 52888
				public ComponentLookup<Game.Companies.StorageCompany> __Game_Companies_StorageCompany_RW_ComponentLookup;

				// Token: 0x0400CE99 RID: 52889
				public ComponentLookup<Game.Buildings.CargoTransportStation> __Game_Buildings_CargoTransportStation_RW_ComponentLookup;

				// Token: 0x0400CE9A RID: 52890
				public BufferLookup<StorageTransferRequest> __Game_Companies_StorageTransferRequest_RW_BufferLookup;

				// Token: 0x0400CE9B RID: 52891
				public BufferLookup<ResourceNeeding> __Game_Buildings_ResourceNeeding_RW_BufferLookup;

				// Token: 0x0400CE9C RID: 52892
				public BufferLookup<CurrentTrading> __Game_Companies_CurrentTrading_RW_BufferLookup;

				// Token: 0x0400CE9D RID: 52893
				[ReadOnly]
				public ComponentLookup<CompanyData> __Game_Companies_CompanyData_RO_ComponentLookup;

				// Token: 0x0400CE9E RID: 52894
				[ReadOnly]
				public BufferLookup<Renter> __Game_Buildings_Renter_RO_BufferLookup;

				// Token: 0x0400CE9F RID: 52895
				[ReadOnly]
				public ComponentLookup<Owner> __Game_Common_Owner_RO_ComponentLookup;

				// Token: 0x0400CEA0 RID: 52896
				[ReadOnly]
				public ComponentLookup<Controller> __Game_Vehicles_Controller_RO_ComponentLookup;

				// Token: 0x0400CEA1 RID: 52897
				public BufferLookup<GuestVehicle> __Game_Vehicles_GuestVehicle_RW_BufferLookup;

				// Token: 0x0400CEA2 RID: 52898
				[ReadOnly]
				public ComponentLookup<ResourceData> __Game_Prefabs_ResourceData_RO_ComponentLookup;
			}
		}

		// Token: 0x02001A67 RID: 6759
		[BurstCompile]
		private struct DeliverJob : IJob
		{
            // Token: 0x06007D46 RID: 32070 RVA: 0x00481170 File Offset: 0x0047F370
            public SmallCity<SCCompanyFinance> m_CompanyFinance;
            private Entity FindCompany(DynamicBuffer<Renter> renters)
			{
				for (int i = 0; i < renters.Length; i++)
				{
					if (this.m_Companies.HasComponent(renters[i].m_Renter))
					{
						return renters[i].m_Renter;
					}
				}
				return Entity.Null;
			}

			// Token: 0x06007D47 RID: 32071 RVA: 0x004811BC File Offset: 0x0047F3BC
			private void AddWork(Entity target, int workAmount)
			{
				if (workAmount <= 0)
				{
					return;
				}
				Owner owner;
				while (this.m_Owners.TryGetComponent(target, out owner))
				{
					target = owner.m_Owner;
					Game.Buildings.CargoTransportStation cargoTransportStation;
					if (this.m_CargoTransportStationData.TryGetComponent(target, out cargoTransportStation))
					{
						cargoTransportStation.m_WorkAmount += (float)workAmount;
						this.m_CargoTransportStationData[target] = cargoTransportStation;
						return;
					}
				}
			}

			// Token: 0x06007D48 RID: 32072 RVA: 0x00481214 File Offset: 0x0047F414
			public void Execute()
			{
				DeliveryTruckAISystem.DeliveredStack deliveredStack;
				while (this.m_DeliveredQueue.TryDequeue(out deliveredStack))
				{
					if (!(this.m_ResourcePrefabs[deliveredStack.resource] == Entity.Null))
					{
						if (deliveredStack.buildingUpkeep && this.m_ResourceNeedingBufs.HasBuffer(deliveredStack.target))
						{
							DynamicBuffer<ResourceNeeding> dynamicBuffer = this.m_ResourceNeedingBufs[deliveredStack.target];
							for (int i = 0; i < dynamicBuffer.Length; i++)
							{
								ResourceNeeding resourceNeeding = dynamicBuffer[i];
								if (deliveredStack.resource == resourceNeeding.m_Resource && deliveredStack.amount == resourceNeeding.m_Amount)
								{
									resourceNeeding.m_Flags = ResourceNeedingFlags.Delivered;
									dynamicBuffer[i] = resourceNeeding;
									break;
								}
							}
						}
						else
						{
							int num = Mathf.RoundToInt((float)deliveredStack.amount * EconomyUtils.GetIndustrialPrice(deliveredStack.resource, this.m_ResourcePrefabs, ref this.m_ResourceDatas));
							float weight = EconomyUtils.GetWeight(deliveredStack.resource, this.m_ResourcePrefabs, ref this.m_ResourceDatas);
							int num2 = Mathf.RoundToInt((float)EconomyUtils.GetTransportCost(deliveredStack.distance, deliveredStack.resource, deliveredStack.amount, weight));
							if (!this.m_Resources.HasBuffer(deliveredStack.target) && this.m_Renters.HasBuffer(deliveredStack.target))
							{
								deliveredStack.target = this.FindCompany(this.m_Renters[deliveredStack.target]);
							}
							if (!this.m_Resources.HasBuffer(deliveredStack.costPayer) && this.m_Renters.HasBuffer(deliveredStack.costPayer))
							{
								deliveredStack.costPayer = this.FindCompany(this.m_Renters[deliveredStack.costPayer]);
							}
							if (!this.m_Resources.HasBuffer(deliveredStack.target))
							{
								if (deliveredStack.moneyRefund && this.m_Resources.HasBuffer(deliveredStack.costPayer) && !this.m_StorageCompanies.HasComponent(deliveredStack.costPayer))
								{
                                    m_CompanyFinance.Get().AddMoney(deliveredStack.costPayer, -num, FinanceType.ResourcePurchases, this.m_Resources[deliveredStack.costPayer]);
                                }
							}
							else
							{
								DynamicBuffer<Game.Economy.Resources> dynamicBuffer2 = this.m_Resources[deliveredStack.target];
								if (deliveredStack.amount < 0)
								{
									int num3 = math.min(-deliveredStack.amount, EconomyUtils.GetResources(deliveredStack.resource, dynamicBuffer2));
									Game.Vehicles.DeliveryTruck deliveryTruck = this.m_DeliveryTrucks[deliveredStack.vehicle];
									deliveryTruck.m_Amount += num3;
									this.m_DeliveryTrucks[deliveredStack.vehicle] = deliveryTruck;
									EconomyUtils.AddResources(deliveredStack.resource, -num3, dynamicBuffer2);
									if (this.m_CurrentTradingBufs.HasBuffer(deliveredStack.costPayer))
									{
										DynamicBuffer<CurrentTrading> dynamicBuffer3 = this.m_CurrentTradingBufs[deliveredStack.costPayer];
										for (int j = 0; j < dynamicBuffer3.Length; j++)
										{
											CurrentTrading currentTrading = dynamicBuffer3[j];
											if (currentTrading.m_TradingResource == deliveredStack.resource && math.abs(currentTrading.m_TradingResourceAmount) == deliveredStack.amount)
											{
												dynamicBuffer3.RemoveAt(j);
												break;
											}
										}
									}
								}
								else
								{
									if (!deliveredStack.moneyRefund)
									{
										EconomyUtils.AddResources(deliveredStack.resource, deliveredStack.amount, dynamicBuffer2);
										this.m_StatisticsEventQueue.Enqueue(new StatisticsEvent
										{
											m_Statistic = StatisticType.CargoCountTruck,
											m_Change = (float)deliveredStack.amount
										});
										if (this.m_CurrentTradingBufs.HasBuffer(deliveredStack.costPayer))
										{
											DynamicBuffer<CurrentTrading> dynamicBuffer4 = this.m_CurrentTradingBufs[deliveredStack.costPayer];
											for (int k = 0; k < dynamicBuffer4.Length; k++)
											{
												CurrentTrading currentTrading2 = dynamicBuffer4[k];
												if (currentTrading2.m_TradingResource == deliveredStack.resource && math.abs(currentTrading2.m_TradingResourceAmount) == deliveredStack.amount)
												{
													dynamicBuffer4.RemoveAt(k);
													break;
												}
											}
										}
									}
									if (this.m_Resources.HasBuffer(deliveredStack.costPayer))
									{
										if (deliveredStack.moneyRefund)
										{
                                            if (!this.m_StorageCompanies.HasComponent(deliveredStack.costPayer)) {
                                                m_CompanyFinance.Get().AddMoney(deliveredStack.costPayer, num, FinanceType.DeliveryIncome, this.m_Resources[deliveredStack.costPayer]);
                                            }

                                            if (!this.m_StorageCompanies.HasComponent(deliveredStack.target)) {
                                                m_CompanyFinance.Get().AddMoney(deliveredStack.target, num, FinanceType.ResourcePurchases, this.m_Resources[deliveredStack.target]);
                                            }
                                        }
										else if (deliveredStack.storageTransfer)
										{
											if (!this.m_StorageCompanies.HasComponent(deliveredStack.costPayer))
											{
												EconomyUtils.AddResources(Resource.Money, -num2, this.m_Resources[deliveredStack.costPayer]);
                                                m_CompanyFinance.Get().AddExpense(deliveredStack.costPayer, num2);
                                            }
											if (this.m_BuyingCompanies.HasComponent(deliveredStack.costPayer))
											{
												BuyingCompany buyingCompany = this.m_BuyingCompanies[deliveredStack.costPayer];
												if (buyingCompany.m_MeanInputTripLength > 0f)
												{
													buyingCompany.m_MeanInputTripLength = math.lerp(buyingCompany.m_MeanInputTripLength, deliveredStack.distance, 0.5f);
												}
												else
												{
													buyingCompany.m_MeanInputTripLength = deliveredStack.distance;
												}
												this.m_BuyingCompanies[deliveredStack.costPayer] = buyingCompany;
											}
										} else if (deliveredStack.costPayer != deliveredStack.target) 
                                            {
                                            if (!this.m_StorageCompanies.HasComponent(deliveredStack.costPayer)) {
                                                m_CompanyFinance.Get().AddMoney(deliveredStack.costPayer, num, FinanceType.DeliveryIncome, this.m_Resources[deliveredStack.costPayer]);
                                            }

                                            if (!this.m_StorageCompanies.HasComponent(deliveredStack.target)) {
                                                m_CompanyFinance.Get().AddMoney(deliveredStack.target, num, FinanceType.ResourcePurchases, this.m_Resources[deliveredStack.target]);
                                            }
                                        }
									}
									if (deliveredStack.amount > 0 && this.m_StorageCompanies.HasComponent(deliveredStack.target) && this.m_StorageTransferRequests.HasBuffer(deliveredStack.target) && (this.m_Owners.HasComponent(deliveredStack.vehicle) || (this.m_Controllers.HasComponent(deliveredStack.vehicle) && this.m_Owners.HasComponent(this.m_Controllers[deliveredStack.vehicle].m_Controller))))
									{
										Entity entity = (this.m_Controllers.HasComponent(deliveredStack.vehicle) ? this.m_Controllers[deliveredStack.vehicle].m_Controller : deliveredStack.vehicle);
										Entity owner = this.m_Owners[entity].m_Owner;
										DynamicBuffer<StorageTransferRequest> dynamicBuffer5 = this.m_StorageTransferRequests[deliveredStack.target];
										for (int l = 0; l < dynamicBuffer5.Length; l++)
										{
											StorageTransferRequest storageTransferRequest = dynamicBuffer5[l];
											if ((storageTransferRequest.m_Flags & StorageTransferFlags.Incoming) != (StorageTransferFlags)0 && storageTransferRequest.m_Target == owner && storageTransferRequest.m_Resource == deliveredStack.resource)
											{
												if (storageTransferRequest.m_Amount > deliveredStack.amount)
												{
													storageTransferRequest.m_Amount -= deliveredStack.amount;
													dynamicBuffer5[l] = storageTransferRequest;
													break;
												}
												deliveredStack.amount -= storageTransferRequest.m_Amount;
												dynamicBuffer5.RemoveAtSwapBack(l);
												l--;
											}
										}
									}
								}
								this.AddWork(deliveredStack.location, math.abs(deliveredStack.amount));
							}
						}
					}
				}
				DeliveryTruckAISystem.RemoveGuestVehicle removeGuestVehicle;
				while (this.m_RemoveGuestVehicleQueue.TryDequeue(out removeGuestVehicle))
				{
					if (this.m_GuestVehicles.HasBuffer(removeGuestVehicle.m_Target))
					{
						CollectionUtils.RemoveValue<GuestVehicle>(this.m_GuestVehicles[removeGuestVehicle.m_Target], new GuestVehicle(removeGuestVehicle.m_Vehicle));
					}
				}
			}

			// Token: 0x0400CEA3 RID: 52899
			public NativeQueue<DeliveryTruckAISystem.DeliveredStack> m_DeliveredQueue;

			// Token: 0x0400CEA4 RID: 52900
			public NativeQueue<DeliveryTruckAISystem.RemoveGuestVehicle> m_RemoveGuestVehicleQueue;

			// Token: 0x0400CEA5 RID: 52901
			public BufferLookup<Game.Economy.Resources> m_Resources;

			// Token: 0x0400CEA6 RID: 52902
			public ComponentLookup<Game.Vehicles.DeliveryTruck> m_DeliveryTrucks;

			// Token: 0x0400CEA7 RID: 52903
			public ComponentLookup<BuyingCompany> m_BuyingCompanies;

			// Token: 0x0400CEA8 RID: 52904
			public ComponentLookup<Game.Companies.StorageCompany> m_StorageCompanies;

			// Token: 0x0400CEA9 RID: 52905
			public ComponentLookup<Game.Buildings.CargoTransportStation> m_CargoTransportStationData;

			// Token: 0x0400CEAA RID: 52906
			[ReadOnly]
			public BufferLookup<Renter> m_Renters;

			// Token: 0x0400CEAB RID: 52907
			[ReadOnly]
			public ComponentLookup<CompanyData> m_Companies;

			// Token: 0x0400CEAC RID: 52908
			[ReadOnly]
			public ComponentLookup<Owner> m_Owners;

			// Token: 0x0400CEAD RID: 52909
			[ReadOnly]
			public ComponentLookup<Controller> m_Controllers;

			// Token: 0x0400CEAE RID: 52910
			public BufferLookup<StorageTransferRequest> m_StorageTransferRequests;

			// Token: 0x0400CEAF RID: 52911
			public BufferLookup<GuestVehicle> m_GuestVehicles;

			// Token: 0x0400CEB0 RID: 52912
			public BufferLookup<ResourceNeeding> m_ResourceNeedingBufs;

			// Token: 0x0400CEB1 RID: 52913
			public BufferLookup<CurrentTrading> m_CurrentTradingBufs;

			// Token: 0x0400CEB2 RID: 52914
			[ReadOnly]
			public ResourcePrefabs m_ResourcePrefabs;

			// Token: 0x0400CEB3 RID: 52915
			[ReadOnly]
			public ComponentLookup<ResourceData> m_ResourceDatas;

			// Token: 0x0400CEB4 RID: 52916
			public EconomyParameterData m_EconomyParameters;

			// Token: 0x0400CEB5 RID: 52917
			public NativeQueue<StatisticsEvent>.ParallelWriter m_StatisticsEventQueue;
		}

		// Token: 0x02001A68 RID: 6760
		[BurstCompile]
		private struct DeliveryTruckTickJob : IJobChunk
		{
			// Token: 0x06007D49 RID: 32073 RVA: 0x00481960 File Offset: 0x0047FB60
			public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				NativeArray<Owner> nativeArray2 = chunk.GetNativeArray<Owner>(ref this.m_OwnerType);
				NativeArray<PrefabRef> nativeArray3 = chunk.GetNativeArray<PrefabRef>(ref this.m_PrefabRefType);
				NativeArray<Car> nativeArray4 = chunk.GetNativeArray<Car>(ref this.m_CarType);
				NativeArray<CarCurrentLane> nativeArray5 = chunk.GetNativeArray<CarCurrentLane>(ref this.m_CurrentLaneType);
				NativeArray<Target> nativeArray6 = chunk.GetNativeArray<Target>(ref this.m_TargetType);
				NativeArray<PathOwner> nativeArray7 = chunk.GetNativeArray<PathOwner>(ref this.m_PathOwnerType);
				NativeArray<PathInformation> nativeArray8 = chunk.GetNativeArray<PathInformation>(ref this.m_PathInformationType);
				BufferAccessor<LayoutElement> bufferAccessor = chunk.GetBufferAccessor<LayoutElement>(ref this.m_LayoutElementType);
				BufferAccessor<CarNavigationLane> bufferAccessor2 = chunk.GetBufferAccessor<CarNavigationLane>(ref this.m_CarNavigationLaneType);
				BufferAccessor<ServiceDispatch> bufferAccessor3 = chunk.GetBufferAccessor<ServiceDispatch>(ref this.m_ServiceDispatchType);
				bool flag = chunk.Has<Unspawned>(ref this.m_UnspawnedType);
				for (int i = 0; i < nativeArray.Length; i++)
				{
					Entity entity = nativeArray[i];
					PrefabRef prefabRef = nativeArray3[i];
					PathInformation pathInformation = nativeArray8[i];
					ref Car ptr = ref nativeArray4.ElementAt(i);
					ref CarCurrentLane ptr2 = ref nativeArray5.ElementAt(i);
					ref PathOwner ptr3 = ref nativeArray7.ElementAt(i);
					ref Target ptr4 = ref nativeArray6.ElementAt(i);
					ref Game.Vehicles.DeliveryTruck valueRW = ref this.m_DeliveryTruckData.GetRefRW(entity).ValueRW;
					Owner owner;
					CollectionUtils.TryGet<Owner>(nativeArray2, i, out owner);
					DynamicBuffer<LayoutElement> dynamicBuffer;
					CollectionUtils.TryGet<LayoutElement>(bufferAccessor, i, out dynamicBuffer);
					DynamicBuffer<CarNavigationLane> dynamicBuffer2;
					CollectionUtils.TryGet<CarNavigationLane>(bufferAccessor2, i, out dynamicBuffer2);
					DynamicBuffer<ServiceDispatch> dynamicBuffer3;
					CollectionUtils.TryGet<ServiceDispatch>(bufferAccessor3, i, out dynamicBuffer3);
					VehicleUtils.CheckUnspawned(unfilteredChunkIndex, entity, ptr2, flag, this.m_CommandBuffer);
					this.Tick(unfilteredChunkIndex, entity, owner, prefabRef, pathInformation, dynamicBuffer, dynamicBuffer3, dynamicBuffer2, ref valueRW, ref ptr, ref ptr2, ref ptr3, ref ptr4);
				}
			}

			// Token: 0x06007D4A RID: 32074 RVA: 0x00481AF8 File Offset: 0x0047FCF8
			private void CancelTransaction(int jobIndex, Entity vehicleEntity, ref Game.Vehicles.DeliveryTruck deliveryTruck, DynamicBuffer<LayoutElement> layout, PathInformation pathInformation, Owner owner)
			{
				if ((deliveryTruck.m_State & DeliveryTruckFlags.TransactionCancelled) != (DeliveryTruckFlags)0U)
				{
					return;
				}
				if (layout.IsCreated && layout.Length != 0)
				{
					for (int i = 0; i < layout.Length; i++)
					{
						Entity vehicle = layout[i].m_Vehicle;
						if (vehicle != vehicleEntity && this.m_DeliveryTruckData.HasComponent(vehicle))
						{
							Game.Vehicles.DeliveryTruck deliveryTruck2 = this.m_DeliveryTruckData[vehicle];
							if ((deliveryTruck2.m_State & DeliveryTruckFlags.Loaded) != (DeliveryTruckFlags)0U && deliveryTruck2.m_Amount > 0)
							{
								if ((deliveryTruck.m_State & DeliveryTruckFlags.Returning) != (DeliveryTruckFlags)0U)
								{
									DeliveryTruckAISystem.DeliveredStack deliveredStack = new DeliveryTruckAISystem.DeliveredStack
									{
										vehicle = vehicle,
										target = owner.m_Owner,
										resource = deliveryTruck2.m_Resource,
										amount = deliveryTruck2.m_Amount,
										costPayer = owner.m_Owner,
										distance = pathInformation.m_Distance
									};
									this.m_DeliveredQueue.Enqueue(deliveredStack);
									if (deliveredStack.amount != 0)
									{
										this.TargetQuantityUpdated(jobIndex, deliveredStack.target, false);
									}
								}
								else
								{
									DeliveryTruckAISystem.DeliveredStack deliveredStack2 = new DeliveryTruckAISystem.DeliveredStack
									{
										vehicle = vehicle,
										target = pathInformation.m_Origin,
										resource = deliveryTruck2.m_Resource,
										amount = deliveryTruck2.m_Amount,
										costPayer = pathInformation.m_Destination,
										distance = 0f,
										storageTransfer = ((deliveryTruck.m_State & DeliveryTruckFlags.StorageTransfer) > (DeliveryTruckFlags)0U)
									};
									this.m_DeliveredQueue.Enqueue(deliveredStack2);
									if (deliveredStack2.amount != 0)
									{
										this.TargetQuantityUpdated(jobIndex, deliveredStack2.target, false);
									}
								}
							}
							else if ((deliveryTruck2.m_State & DeliveryTruckFlags.Loaded) == (DeliveryTruckFlags)0U && (deliveryTruck.m_State & DeliveryTruckFlags.Returning) == (DeliveryTruckFlags)0U)
							{
								DeliveryTruckAISystem.DeliveredStack deliveredStack3 = new DeliveryTruckAISystem.DeliveredStack
								{
									vehicle = vehicle,
									target = pathInformation.m_Destination,
									resource = deliveryTruck2.m_Resource,
									amount = deliveryTruck2.m_Amount,
									distance = 0f,
									costPayer = owner.m_Owner,
									moneyRefund = true
								};
								this.m_DeliveredQueue.Enqueue(deliveredStack3);
								if (deliveredStack3.amount < 0)
								{
									this.TargetQuantityUpdated(jobIndex, deliveredStack3.target, false);
								}
							}
						}
					}
					return;
				}
				if ((deliveryTruck.m_State & DeliveryTruckFlags.Loaded) != (DeliveryTruckFlags)0U && deliveryTruck.m_Amount > 0)
				{
					if ((deliveryTruck.m_State & DeliveryTruckFlags.Returning) != (DeliveryTruckFlags)0U)
					{
						DeliveryTruckAISystem.DeliveredStack deliveredStack4 = new DeliveryTruckAISystem.DeliveredStack
						{
							vehicle = vehicleEntity,
							target = owner.m_Owner,
							resource = deliveryTruck.m_Resource,
							amount = deliveryTruck.m_Amount,
							costPayer = owner.m_Owner,
							distance = pathInformation.m_Distance
						};
						this.m_DeliveredQueue.Enqueue(deliveredStack4);
						if (deliveredStack4.amount != 0)
						{
							this.TargetQuantityUpdated(jobIndex, deliveredStack4.target, false);
							return;
						}
					}
					else
					{
						DeliveryTruckAISystem.DeliveredStack deliveredStack5 = new DeliveryTruckAISystem.DeliveredStack
						{
							vehicle = vehicleEntity,
							target = pathInformation.m_Origin,
							resource = deliveryTruck.m_Resource,
							amount = deliveryTruck.m_Amount,
							costPayer = pathInformation.m_Destination,
							storageTransfer = ((deliveryTruck.m_State & DeliveryTruckFlags.StorageTransfer) > (DeliveryTruckFlags)0U)
						};
						this.m_DeliveredQueue.Enqueue(deliveredStack5);
						if (deliveredStack5.amount != 0)
						{
							this.TargetQuantityUpdated(jobIndex, deliveredStack5.target, false);
							return;
						}
					}
				}
				else if ((deliveryTruck.m_State & DeliveryTruckFlags.Loaded) == (DeliveryTruckFlags)0U && (deliveryTruck.m_State & DeliveryTruckFlags.Returning) == (DeliveryTruckFlags)0U)
				{
					DeliveryTruckAISystem.DeliveredStack deliveredStack6 = new DeliveryTruckAISystem.DeliveredStack
					{
						vehicle = vehicleEntity,
						target = pathInformation.m_Destination,
						resource = deliveryTruck.m_Resource,
						amount = deliveryTruck.m_Amount,
						distance = 0f,
						costPayer = owner.m_Owner,
						moneyRefund = true
					};
					this.m_DeliveredQueue.Enqueue(deliveredStack6);
					if (deliveredStack6.amount < 0)
					{
						this.TargetQuantityUpdated(jobIndex, deliveredStack6.target, false);
					}
				}
			}

			// Token: 0x06007D4B RID: 32075 RVA: 0x00481F08 File Offset: 0x00480108
			private void Tick(int jobIndex, Entity vehicleEntity, Owner owner, PrefabRef prefabRef, PathInformation pathInformation, DynamicBuffer<LayoutElement> layout, DynamicBuffer<ServiceDispatch> serviceDispatchBuf, DynamicBuffer<CarNavigationLane> carNavigationLaneBuf, ref Game.Vehicles.DeliveryTruck deliveryTruck, ref Car car, ref CarCurrentLane currentLane, ref PathOwner pathOwner, ref Target target)
			{
				if (VehicleUtils.ResetUpdatedPath(ref pathOwner))
				{
					DynamicBuffer<PathElement> dynamicBuffer = this.m_PathElements[vehicleEntity];
					PathUtils.ResetPath(ref currentLane, dynamicBuffer, this.m_SlaveLaneData, this.m_OwnerData, this.m_SubLanes);
					if (layout.IsCreated && layout.Length >= 2)
					{
						car.m_Flags |= CarFlags.CannotReverse;
					}
					else
					{
						car.m_Flags &= ~CarFlags.CannotReverse;
					}
					if ((deliveryTruck.m_State & DeliveryTruckFlags.UpkeepDelivery) != (DeliveryTruckFlags)0U && layout.IsCreated && layout.Length >= 2)
					{
						car.m_Flags |= CarFlags.StayOnRoad;
						car.m_Flags &= ~CarFlags.CannotReverse;
					}
					if ((deliveryTruck.m_State & DeliveryTruckFlags.UpdateOwnerQuantity) != (DeliveryTruckFlags)0U)
					{
						deliveryTruck.m_State &= ~DeliveryTruckFlags.UpdateOwnerQuantity;
						this.TargetQuantityUpdated(jobIndex, owner.m_Owner, false);
					}
				}
				if (!this.m_PrefabRefData.HasComponent(target.m_Target) || VehicleUtils.PathfindFailed(pathOwner))
				{
					if ((deliveryTruck.m_State & DeliveryTruckFlags.DummyTraffic) != (DeliveryTruckFlags)0U)
					{
						this.m_RemoveGuestVehicleQueue.Enqueue(new DeliveryTruckAISystem.RemoveGuestVehicle
						{
							m_Vehicle = vehicleEntity,
							m_Target = pathInformation.m_Destination
						});
						VehicleUtils.DeleteVehicle(this.m_CommandBuffer, jobIndex, vehicleEntity, layout);
						return;
					}
					if (VehicleUtils.IsStuck(pathOwner) || (deliveryTruck.m_State & DeliveryTruckFlags.Returning) != (DeliveryTruckFlags)0U)
					{
						if (VehicleUtils.PathfindFailed(pathOwner) || VehicleUtils.IsStuck(pathOwner))
						{
							this.CancelTransaction(jobIndex, vehicleEntity, ref deliveryTruck, layout, pathInformation, owner);
							deliveryTruck.m_State |= DeliveryTruckFlags.TransactionCancelled;
						}
						this.m_RemoveGuestVehicleQueue.Enqueue(new DeliveryTruckAISystem.RemoveGuestVehicle
						{
							m_Vehicle = vehicleEntity,
							m_Target = pathInformation.m_Destination
						});
						VehicleUtils.DeleteVehicle(this.m_CommandBuffer, jobIndex, vehicleEntity, layout);
						return;
					}
					if (VehicleUtils.PathfindFailed(pathOwner) || VehicleUtils.IsStuck(pathOwner))
					{
						this.CancelTransaction(jobIndex, vehicleEntity, ref deliveryTruck, layout, pathInformation, owner);
						deliveryTruck.m_State |= DeliveryTruckFlags.TransactionCancelled;
					}
					deliveryTruck.m_State |= DeliveryTruckFlags.Returning;
					this.m_RemoveGuestVehicleQueue.Enqueue(new DeliveryTruckAISystem.RemoveGuestVehicle
					{
						m_Vehicle = vehicleEntity,
						m_Target = pathInformation.m_Destination
					});
					VehicleUtils.SetTarget(ref pathOwner, ref target, owner.m_Owner);
				}
				else if (VehicleUtils.PathEndReached(currentLane))
				{
					if ((deliveryTruck.m_State & DeliveryTruckFlags.DummyTraffic) != (DeliveryTruckFlags)0U)
					{
						this.m_RemoveGuestVehicleQueue.Enqueue(new DeliveryTruckAISystem.RemoveGuestVehicle
						{
							m_Vehicle = vehicleEntity,
							m_Target = pathInformation.m_Destination
						});
						VehicleUtils.DeleteVehicle(this.m_CommandBuffer, jobIndex, vehicleEntity, layout);
						return;
					}
					bool flag = false;
					if ((deliveryTruck.m_State & DeliveryTruckFlags.UpkeepDelivery) != (DeliveryTruckFlags)0U)
					{
						flag = this.DeliverUpkeep(jobIndex, vehicleEntity, owner.m_Owner, pathInformation, layout, serviceDispatchBuf, carNavigationLaneBuf, ref deliveryTruck, ref car, ref currentLane, ref pathOwner, ref target);
					}
					else
					{
						this.DeliverCargo(jobIndex, vehicleEntity, owner.m_Owner, pathInformation, layout, ref deliveryTruck, ref currentLane);
					}
					if ((deliveryTruck.m_State & DeliveryTruckFlags.Returning) != (DeliveryTruckFlags)0U || !this.m_PrefabRefData.HasComponent(owner.m_Owner))
					{
						this.m_RemoveGuestVehicleQueue.Enqueue(new DeliveryTruckAISystem.RemoveGuestVehicle
						{
							m_Vehicle = vehicleEntity,
							m_Target = pathInformation.m_Destination
						});
						VehicleUtils.DeleteVehicle(this.m_CommandBuffer, jobIndex, vehicleEntity, layout);
						return;
					}
					if (!flag)
					{
						deliveryTruck.m_State |= DeliveryTruckFlags.Returning;
						this.m_RemoveGuestVehicleQueue.Enqueue(new DeliveryTruckAISystem.RemoveGuestVehicle
						{
							m_Vehicle = vehicleEntity,
							m_Target = pathInformation.m_Destination
						});
						VehicleUtils.SetTarget(ref pathOwner, ref target, owner.m_Owner);
					}
				}
				GoodsDeliveryVehicle goodsDeliveryVehicle;
				if ((deliveryTruck.m_State & DeliveryTruckFlags.TransactionCancelled) == (DeliveryTruckFlags)0U && this.m_GoodsDeliveryVehicles.TryGetComponent(vehicleEntity, out goodsDeliveryVehicle) && (deliveryTruck.m_State & DeliveryTruckFlags.Returning) != (DeliveryTruckFlags)0U)
				{
					this.SelectNextDispatch(jobIndex, vehicleEntity, carNavigationLaneBuf, serviceDispatchBuf, ref deliveryTruck, ref goodsDeliveryVehicle, ref car, ref currentLane, ref pathOwner, ref target);
				}
				this.FindPathIfNeeded(vehicleEntity, prefabRef, ref currentLane, ref pathOwner, ref target);
			}

			// Token: 0x06007D4C RID: 32076 RVA: 0x004822F8 File Offset: 0x004804F8
			private bool DeliverUpkeep(int jobIndex, Entity vehicleEntity, Entity truckOwner, PathInformation pathInformation, DynamicBuffer<LayoutElement> layoutElementBuf, DynamicBuffer<ServiceDispatch> serviceDispatchBuf, DynamicBuffer<CarNavigationLane> carNavigationLaneBuf, ref Game.Vehicles.DeliveryTruck deliveryTruck, ref Car car, ref CarCurrentLane currentLane, ref PathOwner pathOwner, ref Target target)
			{
				GoodsDeliveryVehicle goodsDeliveryVehicle;
				if (!this.m_GoodsDeliveryVehicles.TryGetComponent(vehicleEntity, out goodsDeliveryVehicle))
				{
					return false;
				}
				bool flag = false;
				Resource resource = deliveryTruck.m_Resource;
				if (resource == Resource.NoResource && layoutElementBuf.IsCreated && layoutElementBuf.Length != 0)
				{
					for (int i = 0; i < layoutElementBuf.Length; i++)
					{
						Entity vehicle = layoutElementBuf[i].m_Vehicle;
						if (vehicle != vehicleEntity && this.m_DeliveryTruckData.HasComponent(vehicle) && this.m_DeliveryTruckData[vehicle].m_Resource != Resource.NoResource)
						{
							resource = this.m_DeliveryTruckData[vehicle].m_Resource;
							break;
						}
					}
				}
				int num = 0;
				if (this.m_ResourceNeedingBufs.HasBuffer(target.m_Target))
				{
					DynamicBuffer<ResourceNeeding> dynamicBuffer = this.m_ResourceNeedingBufs[target.m_Target];
					for (int j = 0; j < dynamicBuffer.Length; j++)
					{
						ResourceNeeding resourceNeeding = dynamicBuffer[j];
						if (resource == resourceNeeding.m_Resource && resourceNeeding.m_Flags < ResourceNeedingFlags.Delivered)
						{
							num = resourceNeeding.m_Amount;
							break;
						}
					}
				}
				if (layoutElementBuf.IsCreated && layoutElementBuf.Length != 0)
				{
					for (int k = 0; k < layoutElementBuf.Length; k++)
					{
						Entity vehicle2 = layoutElementBuf[k].m_Vehicle;
						if (vehicle2 != vehicleEntity && this.m_DeliveryTruckData.HasComponent(vehicle2))
						{
							Game.Vehicles.DeliveryTruck deliveryTruck2 = this.m_DeliveryTruckData[vehicle2];
							if ((deliveryTruck2.m_State & DeliveryTruckFlags.Loaded) != (DeliveryTruckFlags)0U && deliveryTruck2.m_Amount > 0)
							{
								DeliveryTruckAISystem.DeliveredStack deliveredStack = new DeliveryTruckAISystem.DeliveredStack
								{
									vehicle = vehicleEntity,
									target = target.m_Target,
									location = currentLane.m_Lane,
									resource = resource,
									amount = num,
									costPayer = target.m_Target,
									distance = pathInformation.m_Distance,
									buildingUpkeep = true
								};
								this.m_DeliveredQueue.Enqueue(deliveredStack);
								deliveryTruck2.m_Amount -= num;
								flag |= deliveredStack.amount != 0;
								this.QuantityUpdated(jobIndex, vehicle2, true);
								if (deliveryTruck2.m_Amount <= 0)
								{
									deliveryTruck2.m_State &= ~DeliveryTruckFlags.Loaded;
								}
								this.m_DeliveryTruckData[vehicle2] = deliveryTruck2;
							}
						}
					}
				}
				else if ((deliveryTruck.m_State & DeliveryTruckFlags.Loaded) != (DeliveryTruckFlags)0U && deliveryTruck.m_Amount > 0)
				{
					DeliveryTruckAISystem.DeliveredStack deliveredStack2 = new DeliveryTruckAISystem.DeliveredStack
					{
						vehicle = vehicleEntity,
						target = target.m_Target,
						location = currentLane.m_Lane,
						resource = resource,
						amount = num,
						costPayer = target.m_Target,
						distance = pathInformation.m_Distance,
						buildingUpkeep = true
					};
					this.m_DeliveredQueue.Enqueue(deliveredStack2);
					deliveryTruck.m_Amount -= num;
					flag |= deliveredStack2.amount != 0;
					if (deliveryTruck.m_Amount <= 0)
					{
						deliveryTruck.m_State &= ~DeliveryTruckFlags.Loaded;
					}
				}
				this.QuantityUpdated(jobIndex, vehicleEntity, true);
				if (flag)
				{
					this.TargetQuantityUpdated(jobIndex, target.m_Target, false);
				}
				return this.SelectNextDispatch(jobIndex, vehicleEntity, carNavigationLaneBuf, serviceDispatchBuf, ref deliveryTruck, ref goodsDeliveryVehicle, ref car, ref currentLane, ref pathOwner, ref target);
			}

			// Token: 0x06007D4D RID: 32077 RVA: 0x00482644 File Offset: 0x00480844
			private void DeliverCargo(int jobIndex, Entity truck, Entity truckOwner, PathInformation pathInformation, DynamicBuffer<LayoutElement> layout, ref Game.Vehicles.DeliveryTruck truckDelivery, ref CarCurrentLane currentLane)
			{
				bool flag = false;
				bool flag2 = false;
				if (layout.IsCreated && layout.Length != 0)
				{
					for (int i = 0; i < layout.Length; i++)
					{
						Entity vehicle = layout[i].m_Vehicle;
						if (vehicle != truck && this.m_DeliveryTruckData.HasComponent(vehicle))
						{
							Game.Vehicles.DeliveryTruck deliveryTruck = this.m_DeliveryTruckData[vehicle];
							if ((deliveryTruck.m_State & DeliveryTruckFlags.Loaded) != (DeliveryTruckFlags)0U && deliveryTruck.m_Amount > 0)
							{
								DeliveryTruckAISystem.DeliveredStack deliveredStack = new DeliveryTruckAISystem.DeliveredStack
								{
									vehicle = vehicle,
									target = pathInformation.m_Destination,
									location = currentLane.m_Lane,
									resource = deliveryTruck.m_Resource,
									amount = deliveryTruck.m_Amount,
									costPayer = truckOwner,
									distance = pathInformation.m_Distance
								};
								this.m_DeliveredQueue.Enqueue(deliveredStack);
								flag2 |= deliveredStack.amount != 0;
							}
							deliveryTruck.m_State ^= DeliveryTruckFlags.Loaded;
							if ((deliveryTruck.m_State & DeliveryTruckFlags.Loaded) == (DeliveryTruckFlags)0U && (truckDelivery.m_State & DeliveryTruckFlags.Returning) == (DeliveryTruckFlags)0U && this.m_ReturnLoadData.HasComponent(vehicle))
							{
								ReturnLoad returnLoad = this.m_ReturnLoadData[vehicle];
								if (returnLoad.m_Amount > 0)
								{
									DeliveryTruckAISystem.DeliveredStack deliveredStack2 = new DeliveryTruckAISystem.DeliveredStack
									{
										vehicle = vehicle,
										target = pathInformation.m_Destination,
										location = currentLane.m_Lane,
										resource = returnLoad.m_Resource,
										amount = -returnLoad.m_Amount,
										costPayer = truckOwner,
										distance = pathInformation.m_Distance
									};
									this.m_DeliveredQueue.Enqueue(deliveredStack2);
									flag2 |= deliveredStack2.amount != 0;
									deliveryTruck.m_State |= DeliveryTruckFlags.Loaded;
									deliveryTruck.m_Resource = returnLoad.m_Resource;
									deliveryTruck.m_Amount = 0;
									flag = true;
								}
								this.m_ReturnLoadData[vehicle] = default(ReturnLoad);
							}
							this.m_DeliveryTruckData[vehicle] = deliveryTruck;
							this.QuantityUpdated(jobIndex, vehicle, flag);
						}
					}
				}
				if ((truckDelivery.m_State & DeliveryTruckFlags.Loaded) != (DeliveryTruckFlags)0U && truckDelivery.m_Amount > 0)
				{
					DeliveryTruckAISystem.DeliveredStack deliveredStack3 = new DeliveryTruckAISystem.DeliveredStack
					{
						vehicle = truck,
						target = pathInformation.m_Destination,
						location = currentLane.m_Lane,
						resource = truckDelivery.m_Resource,
						amount = truckDelivery.m_Amount,
						costPayer = truckOwner,
						distance = pathInformation.m_Distance,
						buildingUpkeep = false
					};
					this.m_DeliveredQueue.Enqueue(deliveredStack3);
					flag2 |= deliveredStack3.amount != 0;
				}
				if ((truckDelivery.m_State & DeliveryTruckFlags.UpdateSellerQuantity) != (DeliveryTruckFlags)0U)
				{
					truckDelivery.m_State &= ~DeliveryTruckFlags.UpdateSellerQuantity;
					int amount = truckDelivery.m_Amount;
					truckDelivery.m_Amount = 0;
					DeliveryTruckAISystem.DeliveredStack deliveredStack4 = new DeliveryTruckAISystem.DeliveredStack
					{
						vehicle = truck,
						target = pathInformation.m_Destination,
						location = currentLane.m_Lane,
						resource = truckDelivery.m_Resource,
						amount = -amount,
						costPayer = truckOwner,
						distance = pathInformation.m_Distance
					};
					this.m_DeliveredQueue.Enqueue(deliveredStack4);
					flag2 |= deliveredStack4.amount != 0;
					if (layout.IsCreated && layout.Length != 0)
					{
						for (int j = 0; j < layout.Length; j++)
						{
							Entity vehicle2 = layout[j].m_Vehicle;
							if (vehicle2 != truck && this.m_DeliveryTruckData.HasComponent(vehicle2))
							{
								Game.Vehicles.DeliveryTruck deliveryTruck2 = this.m_DeliveryTruckData[vehicle2];
								int amount2 = deliveryTruck2.m_Amount;
								deliveryTruck2.m_Amount = 0;
								this.m_DeliveryTruckData[vehicle2] = deliveryTruck2;
								DeliveryTruckAISystem.DeliveredStack deliveredStack5 = new DeliveryTruckAISystem.DeliveredStack
								{
									vehicle = vehicle2,
									target = pathInformation.m_Destination,
									location = currentLane.m_Lane,
									resource = deliveryTruck2.m_Resource,
									amount = -amount2,
									costPayer = truckOwner,
									distance = pathInformation.m_Distance
								};
								this.m_DeliveredQueue.Enqueue(deliveredStack5);
								flag2 |= deliveredStack5.amount != 0;
							}
						}
					}
				}
				truckDelivery.m_State ^= DeliveryTruckFlags.Loaded;
				flag = false;
				if ((truckDelivery.m_State & (DeliveryTruckFlags.Returning | DeliveryTruckFlags.Loaded)) == (DeliveryTruckFlags)0U && this.m_ReturnLoadData.HasComponent(truck))
				{
					ReturnLoad returnLoad2 = this.m_ReturnLoadData[truck];
					if (returnLoad2.m_Amount > 0)
					{
						DeliveryTruckAISystem.DeliveredStack deliveredStack6 = new DeliveryTruckAISystem.DeliveredStack
						{
							vehicle = truck,
							target = pathInformation.m_Destination,
							location = currentLane.m_Lane,
							resource = returnLoad2.m_Resource,
							amount = -returnLoad2.m_Amount,
							costPayer = truckOwner,
							distance = pathInformation.m_Distance
						};
						this.m_DeliveredQueue.Enqueue(deliveredStack6);
						flag2 |= deliveredStack6.amount != 0;
						truckDelivery.m_State |= DeliveryTruckFlags.Loaded;
						truckDelivery.m_Resource = returnLoad2.m_Resource;
						truckDelivery.m_Amount = 0;
						flag = true;
					}
					this.m_ReturnLoadData[truck] = default(ReturnLoad);
				}
				if (flag)
				{
					truckDelivery.m_State |= DeliveryTruckFlags.Buying;
				}
				this.QuantityUpdated(jobIndex, truck, flag);
				if (flag2)
				{
					this.TargetQuantityUpdated(jobIndex, pathInformation.m_Destination, false);
				}
			}

			// Token: 0x06007D4E RID: 32078 RVA: 0x00482BF4 File Offset: 0x00480DF4
			private void QuantityUpdated(int jobIndex, Entity vehicleEntity, bool resourceChanged)
			{
				if (this.m_SubObjects.HasBuffer(vehicleEntity))
				{
					if (resourceChanged)
					{
						this.m_CommandBuffer.AddComponent<Updated>(jobIndex, vehicleEntity, default(Updated));
						return;
					}
					DynamicBuffer<Game.Objects.SubObject> dynamicBuffer = this.m_SubObjects[vehicleEntity];
					for (int i = 0; i < dynamicBuffer.Length; i++)
					{
						Entity subObject = dynamicBuffer[i].m_SubObject;
						this.m_CommandBuffer.AddComponent<BatchesUpdated>(jobIndex, subObject, default(BatchesUpdated));
					}
				}
			}

			// Token: 0x06007D4F RID: 32079 RVA: 0x00482C70 File Offset: 0x00480E70
			private void TargetQuantityUpdated(int jobIndex, Entity buildingEntity, bool updateAll = false)
			{
				PropertyRenter propertyRenter;
				if (this.m_PropertyData.TryGetComponent(buildingEntity, out propertyRenter))
				{
					buildingEntity = propertyRenter.m_Property;
				}
				DynamicBuffer<Game.Objects.SubObject> dynamicBuffer;
				if (this.m_SubObjects.TryGetBuffer(buildingEntity, out dynamicBuffer))
				{
					for (int i = 0; i < dynamicBuffer.Length; i++)
					{
						Entity subObject = dynamicBuffer[i].m_SubObject;
						bool flag = false;
						if (updateAll || this.m_QuantityData.HasComponent(subObject))
						{
							this.m_CommandBuffer.AddComponent<BatchesUpdated>(jobIndex, subObject, default(BatchesUpdated));
							flag = true;
						}
						this.TargetQuantityUpdated(jobIndex, subObject, flag);
					}
				}
			}

			// Token: 0x06007D50 RID: 32080 RVA: 0x00482D00 File Offset: 0x00480F00
			private void FindPathIfNeeded(Entity vehicleEntity, PrefabRef prefabRef, ref CarCurrentLane currentLane, ref PathOwner pathOwner, ref Target target)
			{
				if (VehicleUtils.RequireNewPath(pathOwner))
				{
					CarData carData = this.m_PrefabCarData[prefabRef.m_Prefab];
					PathfindParameters pathfindParameters = new PathfindParameters
					{
						m_MaxSpeed = carData.m_MaxSpeed,
						m_WalkSpeed = 5.555556f,
						m_Weights = new PathfindWeights(1f, 1f, 1f, 1f),
						m_Methods = (PathMethod.Road | PathMethod.CargoLoading),
						m_IgnoredRules = VehicleUtils.GetIgnoredPathfindRules(carData)
					};
					SetupQueueTarget setupQueueTarget = new SetupQueueTarget
					{
						m_Type = SetupTargetType.CurrentLocation,
						m_Methods = (PathMethod.Road | PathMethod.CargoLoading),
						m_RoadTypes = RoadTypes.Car,
						m_RandomCost = 30f
					};
					SetupQueueTarget setupQueueTarget2 = new SetupQueueTarget
					{
						m_Type = SetupTargetType.CurrentLocation,
						m_Methods = (PathMethod.Road | PathMethod.CargoLoading),
						m_RoadTypes = RoadTypes.Car,
						m_Entity = target.m_Target,
						m_RandomCost = 30f
					};
					SetupQueueItem setupQueueItem = new SetupQueueItem(vehicleEntity, pathfindParameters, setupQueueTarget, setupQueueTarget2);
					VehicleUtils.SetupPathfind(ref currentLane, ref pathOwner, this.m_PathfindQueue, setupQueueItem);
				}
			}

			// Token: 0x06007D51 RID: 32081 RVA: 0x00482E28 File Offset: 0x00481028
			private bool SelectNextDispatch(int jobIndex, Entity vehicleEntity, DynamicBuffer<CarNavigationLane> carNavigationLanes, DynamicBuffer<ServiceDispatch> serviceDispatches, ref Game.Vehicles.DeliveryTruck deliveryTruck, ref GoodsDeliveryVehicle goodsDeliveryVehicle, ref Car car, ref CarCurrentLane currentLane, ref PathOwner pathOwner, ref Target target)
			{
				if ((deliveryTruck.m_State & DeliveryTruckFlags.Returning) == (DeliveryTruckFlags)0U && serviceDispatches.Length > 0)
				{
					serviceDispatches.RemoveAt(0);
				}
				while (serviceDispatches.Length > 0)
				{
					Entity request = serviceDispatches[0].m_Request;
					Entity entity = Entity.Null;
					GoodsDeliveryRequest goodsDeliveryRequest;
					if (this.m_GoodsDeliveryRequests.TryGetComponent(request, out goodsDeliveryRequest))
					{
						entity = goodsDeliveryRequest.m_ResourceNeeder;
					}
					if (this.m_EntityLookup.Exists(entity))
					{
						deliveryTruck.m_State &= ~DeliveryTruckFlags.Returning;
						Entity entity2 = this.m_CommandBuffer.CreateEntity(jobIndex, this.m_HandleRequestArchetype);
						this.m_CommandBuffer.SetComponent<HandleRequest>(jobIndex, entity2, new HandleRequest(request, vehicleEntity, false, true));
						if (this.m_PathElements.HasBuffer(request))
						{
							DynamicBuffer<PathElement> dynamicBuffer = this.m_PathElements[request];
							if (dynamicBuffer.Length != 0)
							{
								DynamicBuffer<PathElement> dynamicBuffer2 = this.m_PathElements[vehicleEntity];
								PathUtils.TrimPath(dynamicBuffer2, ref pathOwner);
								float num = goodsDeliveryVehicle.m_PathElementTime * (float)dynamicBuffer2.Length + this.m_PathInformations[request].m_Duration;
								int num2;
								if (PathUtils.TryAppendPath(ref currentLane, carNavigationLanes, dynamicBuffer2, dynamicBuffer, this.m_SlaveLaneData, this.m_OwnerData, this.m_SubLanes, out num2))
								{
									car.m_Flags |= CarFlags.StayOnRoad;
									goodsDeliveryVehicle.m_PathElementTime = num / (float)math.max(1, dynamicBuffer2.Length);
									target.m_Target = entity;
									VehicleUtils.ClearEndOfPath(ref currentLane, carNavigationLanes);
									return true;
								}
							}
						}
						VehicleUtils.SetTarget(ref pathOwner, ref target, entity);
						return true;
					}
					serviceDispatches.RemoveAt(0);
				}
				return false;
			}

			// Token: 0x06007D52 RID: 32082 RVA: 0x00482FB1 File Offset: 0x004811B1
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400CEB6 RID: 52918
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400CEB7 RID: 52919
			[ReadOnly]
			public ComponentTypeHandle<Owner> m_OwnerType;

			// Token: 0x0400CEB8 RID: 52920
			[ReadOnly]
			public ComponentTypeHandle<Unspawned> m_UnspawnedType;

			// Token: 0x0400CEB9 RID: 52921
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> m_PrefabRefType;

			// Token: 0x0400CEBA RID: 52922
			[ReadOnly]
			public ComponentTypeHandle<PathInformation> m_PathInformationType;

			// Token: 0x0400CEBB RID: 52923
			[ReadOnly]
			public BufferTypeHandle<LayoutElement> m_LayoutElementType;

			// Token: 0x0400CEBC RID: 52924
			public ComponentTypeHandle<Car> m_CarType;

			// Token: 0x0400CEBD RID: 52925
			public ComponentTypeHandle<CarCurrentLane> m_CurrentLaneType;

			// Token: 0x0400CEBE RID: 52926
			public ComponentTypeHandle<Target> m_TargetType;

			// Token: 0x0400CEBF RID: 52927
			public ComponentTypeHandle<PathOwner> m_PathOwnerType;

			// Token: 0x0400CEC0 RID: 52928
			public BufferTypeHandle<CarNavigationLane> m_CarNavigationLaneType;

			// Token: 0x0400CEC1 RID: 52929
			public BufferTypeHandle<ServiceDispatch> m_ServiceDispatchType;

			// Token: 0x0400CEC2 RID: 52930
			[ReadOnly]
			public ComponentLookup<Owner> m_OwnerData;

			// Token: 0x0400CEC3 RID: 52931
			[ReadOnly]
			public ComponentLookup<Quantity> m_QuantityData;

			// Token: 0x0400CEC4 RID: 52932
			[ReadOnly]
			public ComponentLookup<SlaveLane> m_SlaveLaneData;

			// Token: 0x0400CEC5 RID: 52933
			[ReadOnly]
			public ComponentLookup<CarData> m_PrefabCarData;

			// Token: 0x0400CEC6 RID: 52934
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_PrefabRefData;

			// Token: 0x0400CEC7 RID: 52935
			[ReadOnly]
			public ComponentLookup<PropertyRenter> m_PropertyData;

			// Token: 0x0400CEC8 RID: 52936
			[ReadOnly]
			public ComponentLookup<GoodsDeliveryVehicle> m_GoodsDeliveryVehicles;

			// Token: 0x0400CEC9 RID: 52937
			[ReadOnly]
			public ComponentLookup<GoodsDeliveryRequest> m_GoodsDeliveryRequests;

			// Token: 0x0400CECA RID: 52938
			[ReadOnly]
			public ComponentLookup<PathInformation> m_PathInformations;

			// Token: 0x0400CECB RID: 52939
			[ReadOnly]
			public BufferLookup<Game.Objects.SubObject> m_SubObjects;

			// Token: 0x0400CECC RID: 52940
			[ReadOnly]
			public BufferLookup<Game.Net.SubLane> m_SubLanes;

			// Token: 0x0400CECD RID: 52941
			[ReadOnly]
			public BufferLookup<ResourceNeeding> m_ResourceNeedingBufs;

			// Token: 0x0400CECE RID: 52942
			[NativeDisableParallelForRestriction]
			public ComponentLookup<Game.Vehicles.DeliveryTruck> m_DeliveryTruckData;

			// Token: 0x0400CECF RID: 52943
			[NativeDisableParallelForRestriction]
			public ComponentLookup<ReturnLoad> m_ReturnLoadData;

			// Token: 0x0400CED0 RID: 52944
			[NativeDisableParallelForRestriction]
			public BufferLookup<PathElement> m_PathElements;

			// Token: 0x0400CED1 RID: 52945
			[ReadOnly]
			public EntityStorageInfoLookup m_EntityLookup;

			// Token: 0x0400CED2 RID: 52946
			[ReadOnly]
			public EntityArchetype m_HandleRequestArchetype;

			// Token: 0x0400CED3 RID: 52947
			public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

			// Token: 0x0400CED4 RID: 52948
			public NativeQueue<SetupQueueItem>.ParallelWriter m_PathfindQueue;

			// Token: 0x0400CED5 RID: 52949
			public NativeQueue<DeliveryTruckAISystem.DeliveredStack>.ParallelWriter m_DeliveredQueue;

			// Token: 0x0400CED6 RID: 52950
			public NativeQueue<DeliveryTruckAISystem.RemoveGuestVehicle>.ParallelWriter m_RemoveGuestVehicleQueue;
		}

		// Token: 0x02001A69 RID: 6761
		private struct TypeHandle
		{
			// Token: 0x06007D53 RID: 32083 RVA: 0x00482FC0 File Offset: 0x004811C0
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Common_Owner_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Owner>(true);
				this.__Game_Objects_Unspawned_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Unspawned>(true);
				this.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle = state.GetComponentTypeHandle<PrefabRef>(true);
				this.__Game_Pathfind_PathInformation_RO_ComponentTypeHandle = state.GetComponentTypeHandle<PathInformation>(true);
				this.__Game_Vehicles_LayoutElement_RO_BufferTypeHandle = state.GetBufferTypeHandle<LayoutElement>(true);
				this.__Game_Vehicles_Car_RW_ComponentTypeHandle = state.GetComponentTypeHandle<Car>(false);
				this.__Game_Vehicles_CarCurrentLane_RW_ComponentTypeHandle = state.GetComponentTypeHandle<CarCurrentLane>(false);
				this.__Game_Common_Target_RW_ComponentTypeHandle = state.GetComponentTypeHandle<Target>(false);
				this.__Game_Pathfind_PathOwner_RW_ComponentTypeHandle = state.GetComponentTypeHandle<PathOwner>(false);
				this.__Game_Vehicles_CarNavigationLane_RW_BufferTypeHandle = state.GetBufferTypeHandle<CarNavigationLane>(false);
				this.__Game_Simulation_ServiceDispatch_RW_BufferTypeHandle = state.GetBufferTypeHandle<ServiceDispatch>(false);
				this.__Game_Common_Owner_RO_ComponentLookup = state.GetComponentLookup<Owner>(true);
				this.__Game_Objects_Quantity_RO_ComponentLookup = state.GetComponentLookup<Quantity>(true);
				this.__Game_Net_SlaveLane_RO_ComponentLookup = state.GetComponentLookup<SlaveLane>(true);
				this.__Game_Prefabs_CarData_RO_ComponentLookup = state.GetComponentLookup<CarData>(true);
				this.__Game_Prefabs_PrefabRef_RO_ComponentLookup = state.GetComponentLookup<PrefabRef>(true);
				this.__Game_Buildings_PropertyRenter_RO_ComponentLookup = state.GetComponentLookup<PropertyRenter>(true);
				this.__Game_Simulation_GoodsDeliveryRequest_RO_ComponentLookup = state.GetComponentLookup<GoodsDeliveryRequest>(true);
				this.__Game_Vehicles_GoodsDeliveryVehicle_RO_ComponentLookup = state.GetComponentLookup<GoodsDeliveryVehicle>(true);
				this.__Game_Pathfind_PathInformation_RO_ComponentLookup = state.GetComponentLookup<PathInformation>(true);
				this.__Game_Objects_SubObject_RO_BufferLookup = state.GetBufferLookup<Game.Objects.SubObject>(true);
				this.__Game_Net_SubLane_RO_BufferLookup = state.GetBufferLookup<Game.Net.SubLane>(true);
				this.__Game_Buildings_ResourceNeeding_RO_BufferLookup = state.GetBufferLookup<ResourceNeeding>(true);
				this.__Game_Vehicles_DeliveryTruck_RW_ComponentLookup = state.GetComponentLookup<Game.Vehicles.DeliveryTruck>(false);
				this.__Game_Vehicles_ReturnLoad_RW_ComponentLookup = state.GetComponentLookup<ReturnLoad>(false);
				this.__Game_Pathfind_PathElement_RW_BufferLookup = state.GetBufferLookup<PathElement>(false);
				this.__EntityStorageInfoLookup = state.GetEntityStorageInfoLookup();
			}

			// Token: 0x0400CED7 RID: 52951
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			// Token: 0x0400CED8 RID: 52952
			[ReadOnly]
			public ComponentTypeHandle<Owner> __Game_Common_Owner_RO_ComponentTypeHandle;

			// Token: 0x0400CED9 RID: 52953
			[ReadOnly]
			public ComponentTypeHandle<Unspawned> __Game_Objects_Unspawned_RO_ComponentTypeHandle;

			// Token: 0x0400CEDA RID: 52954
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentTypeHandle;

			// Token: 0x0400CEDB RID: 52955
			[ReadOnly]
			public ComponentTypeHandle<PathInformation> __Game_Pathfind_PathInformation_RO_ComponentTypeHandle;

			// Token: 0x0400CEDC RID: 52956
			[ReadOnly]
			public BufferTypeHandle<LayoutElement> __Game_Vehicles_LayoutElement_RO_BufferTypeHandle;

			// Token: 0x0400CEDD RID: 52957
			public ComponentTypeHandle<Car> __Game_Vehicles_Car_RW_ComponentTypeHandle;

			// Token: 0x0400CEDE RID: 52958
			public ComponentTypeHandle<CarCurrentLane> __Game_Vehicles_CarCurrentLane_RW_ComponentTypeHandle;

			// Token: 0x0400CEDF RID: 52959
			public ComponentTypeHandle<Target> __Game_Common_Target_RW_ComponentTypeHandle;

			// Token: 0x0400CEE0 RID: 52960
			public ComponentTypeHandle<PathOwner> __Game_Pathfind_PathOwner_RW_ComponentTypeHandle;

			// Token: 0x0400CEE1 RID: 52961
			public BufferTypeHandle<CarNavigationLane> __Game_Vehicles_CarNavigationLane_RW_BufferTypeHandle;

			// Token: 0x0400CEE2 RID: 52962
			public BufferTypeHandle<ServiceDispatch> __Game_Simulation_ServiceDispatch_RW_BufferTypeHandle;

			// Token: 0x0400CEE3 RID: 52963
			[ReadOnly]
			public ComponentLookup<Owner> __Game_Common_Owner_RO_ComponentLookup;

			// Token: 0x0400CEE4 RID: 52964
			[ReadOnly]
			public ComponentLookup<Quantity> __Game_Objects_Quantity_RO_ComponentLookup;

			// Token: 0x0400CEE5 RID: 52965
			[ReadOnly]
			public ComponentLookup<SlaveLane> __Game_Net_SlaveLane_RO_ComponentLookup;

			// Token: 0x0400CEE6 RID: 52966
			[ReadOnly]
			public ComponentLookup<CarData> __Game_Prefabs_CarData_RO_ComponentLookup;

			// Token: 0x0400CEE7 RID: 52967
			[ReadOnly]
			public ComponentLookup<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentLookup;

			// Token: 0x0400CEE8 RID: 52968
			[ReadOnly]
			public ComponentLookup<PropertyRenter> __Game_Buildings_PropertyRenter_RO_ComponentLookup;

			// Token: 0x0400CEE9 RID: 52969
			[ReadOnly]
			public ComponentLookup<GoodsDeliveryRequest> __Game_Simulation_GoodsDeliveryRequest_RO_ComponentLookup;

			// Token: 0x0400CEEA RID: 52970
			[ReadOnly]
			public ComponentLookup<GoodsDeliveryVehicle> __Game_Vehicles_GoodsDeliveryVehicle_RO_ComponentLookup;

			// Token: 0x0400CEEB RID: 52971
			[ReadOnly]
			public ComponentLookup<PathInformation> __Game_Pathfind_PathInformation_RO_ComponentLookup;

			// Token: 0x0400CEEC RID: 52972
			[ReadOnly]
			public BufferLookup<Game.Objects.SubObject> __Game_Objects_SubObject_RO_BufferLookup;

			// Token: 0x0400CEED RID: 52973
			[ReadOnly]
			public BufferLookup<Game.Net.SubLane> __Game_Net_SubLane_RO_BufferLookup;

			// Token: 0x0400CEEE RID: 52974
			[ReadOnly]
			public BufferLookup<ResourceNeeding> __Game_Buildings_ResourceNeeding_RO_BufferLookup;

			// Token: 0x0400CEEF RID: 52975
			public ComponentLookup<Game.Vehicles.DeliveryTruck> __Game_Vehicles_DeliveryTruck_RW_ComponentLookup;

			// Token: 0x0400CEF0 RID: 52976
			public ComponentLookup<ReturnLoad> __Game_Vehicles_ReturnLoad_RW_ComponentLookup;

			// Token: 0x0400CEF1 RID: 52977
			public BufferLookup<PathElement> __Game_Pathfind_PathElement_RW_BufferLookup;

			// Token: 0x0400CEF2 RID: 52978
			[ReadOnly]
			public EntityStorageInfoLookup __EntityStorageInfoLookup;
		}
	}
}

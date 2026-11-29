using System;
using System.Runtime.CompilerServices;
using Colossal.Collections;
using Game.Common;
using Game.Economy;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Entities.Internal;
using UnityEngine.Scripting;
using Game;
using Game.Buildings;

namespace BitulaMod.Override
{
	// Token: 0x020014A6 RID: 5286
	public partial class ResourcesInitializeSystem : GameSystemBase
	{
		// Token: 0x06006566 RID: 25958 RVA: 0x0035B5F0 File Offset: 0x003597F0
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_ResourceSystem = base.World.GetOrCreateSystemManaged<ResourceSystem>();
			this.m_Additions = base.GetEntityQuery(new EntityQueryDesc[]
			{
				new EntityQueryDesc
				{
					All = new ComponentType[]
					{
						ComponentType.ReadWrite<Resources>(),
						ComponentType.ReadWrite<PrefabRef>()
					},
					Any = new ComponentType[]
					{
						ComponentType.ReadOnly<Created>(),
						ComponentType.ReadOnly<Updated>()
					},
					None = new ComponentType[]
					{
						ComponentType.ReadOnly<Temp>(),
						ComponentType.ReadOnly<Game.Buildings.ServiceUpgrade>()
					}
				}
			});
			base.RequireForUpdate(this.m_Additions);
		}

		// Token: 0x06006567 RID: 25959 RVA: 0x0035B6A8 File Offset: 0x003598A8
		[Preserve]
		protected override void OnUpdate()
		{
			ResourcesInitializeSystem.InitializeCityServiceJob initializeCityServiceJob = default(ResourcesInitializeSystem.InitializeCityServiceJob);
			initializeCityServiceJob.m_PrefabType = InternalCompilerInterface.GetComponentTypeHandle<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			initializeCityServiceJob.m_InstalledUpgradeType = InternalCompilerInterface.GetBufferTypeHandle<InstalledUpgrade>(ref this.__TypeHandle.__Game_Buildings_InstalledUpgrade_RO_BufferTypeHandle, ref base.CheckedStateRef);
			initializeCityServiceJob.m_CreatedType = InternalCompilerInterface.GetComponentTypeHandle<Created>(ref this.__TypeHandle.__Game_Common_Created_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			initializeCityServiceJob.m_ResourcesType = InternalCompilerInterface.GetBufferTypeHandle<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferTypeHandle, ref base.CheckedStateRef);
			initializeCityServiceJob.m_ResourceConsumerType = InternalCompilerInterface.GetComponentTypeHandle<Game.Buildings.ResourceConsumer>(ref this.__TypeHandle.__Game_Buildings_ResourceConsumer_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			initializeCityServiceJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			initializeCityServiceJob.m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef);
			initializeCityServiceJob.m_InitialResourceDatas = InternalCompilerInterface.GetBufferLookup<InitialResourceData>(ref this.__TypeHandle.__Game_Prefabs_InitialResourceData_RO_BufferLookup, ref base.CheckedStateRef);
			initializeCityServiceJob.m_ServiceUpkeepDatas = InternalCompilerInterface.GetBufferLookup<ServiceUpkeepData>(ref this.__TypeHandle.__Game_Prefabs_ServiceUpkeepData_RO_BufferLookup, ref base.CheckedStateRef);
			initializeCityServiceJob.m_ResourceConsumers = InternalCompilerInterface.GetComponentLookup<Game.Buildings.ResourceConsumer>(ref this.__TypeHandle.__Game_Buildings_ResourceConsumer_RW_ComponentLookup, ref base.CheckedStateRef);
			initializeCityServiceJob.m_CreatedDatas = InternalCompilerInterface.GetComponentLookup<Created>(ref this.__TypeHandle.__Game_Common_Created_RO_ComponentLookup, ref base.CheckedStateRef);
			initializeCityServiceJob.m_ResourcePrefabs = this.m_ResourceSystem.GetPrefabs();
            initializeCityServiceJob.m_RealisticStorage = Mod.Settings.RealisticStorage;
            ResourcesInitializeSystem.InitializeCityServiceJob initializeCityServiceJob2 = initializeCityServiceJob;
			base.Dependency = initializeCityServiceJob2.ScheduleParallel(this.m_Additions, base.Dependency);
			this.m_ResourceSystem.AddPrefabsReader(base.Dependency);
		}

		// Token: 0x06006568 RID: 25960 RVA: 0x0035B83C File Offset: 0x00359A3C
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			entityQueryBuilder.Dispose();
		}

		// Token: 0x06006569 RID: 25961 RVA: 0x0035B85D File Offset: 0x00359A5D
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x0600656A RID: 25962 RVA: 0x00006FBB File Offset: 0x000051BB
		[Preserve]
		public ResourcesInitializeSystem()
		{
		}

		// Token: 0x04008E3B RID: 36411
		private EntityQuery m_Additions;

		// Token: 0x04008E3C RID: 36412
		private ResourceSystem m_ResourceSystem;

		// Token: 0x04008E3D RID: 36413
		private ResourcesInitializeSystem.TypeHandle __TypeHandle;

		// Token: 0x020014A7 RID: 5287
		[BurstCompile]
		private struct InitializeCityServiceJob : IJobChunk
		{
            // Token: 0x0600656B RID: 25963 RVA: 0x0035B884 File Offset: 0x00359A84
            public bool m_RealisticStorage;
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				NativeArray<int> nativeArray = new NativeArray<int>(EconomyUtils.ResourceCount, Allocator.Temp, NativeArrayOptions.ClearMemory);
				NativeList<ServiceUpkeepData> nativeList = new NativeList<ServiceUpkeepData>(4, Allocator.Temp);
				NativeArray<PrefabRef> nativeArray2 = chunk.GetNativeArray<PrefabRef>(ref this.m_PrefabType);
				BufferAccessor<InstalledUpgrade> bufferAccessor = chunk.GetBufferAccessor<InstalledUpgrade>(ref this.m_InstalledUpgradeType);
				bool flag = chunk.Has<Created>(ref this.m_CreatedType);
				BufferAccessor<Resources> bufferAccessor2 = chunk.GetBufferAccessor<Resources>(ref this.m_ResourcesType);
				NativeArray<Game.Buildings.ResourceConsumer> nativeArray3 = chunk.GetNativeArray<Game.Buildings.ResourceConsumer>(ref this.m_ResourceConsumerType);
				for (int i = 0; i < chunk.Count; i++)
				{
					PrefabRef prefabRef = nativeArray2[i];
					DynamicBuffer<Resources> dynamicBuffer = bufferAccessor2[i];
					if (flag)
					{
						this.ProcessAddition(prefabRef, dynamicBuffer);
					}
					if (bufferAccessor.Length != 0)
					{
						foreach (InstalledUpgrade installedUpgrade in bufferAccessor[i])
						{
							PrefabRef prefabRef2;
							if (this.m_CreatedDatas.HasComponent(installedUpgrade.m_Upgrade) && this.m_Prefabs.TryGetComponent(installedUpgrade.m_Upgrade, out prefabRef2))
							{
								this.ProcessAddition(prefabRef2, dynamicBuffer);
							}
						}
					}
					nativeArray.Fill(0);
					nativeList.Clear();
					DynamicBuffer<ServiceUpkeepData> dynamicBuffer2;
					if (this.m_ServiceUpkeepDatas.TryGetBuffer(prefabRef, out dynamicBuffer2))
					{
						this.AddStorageTargets(nativeArray, dynamicBuffer2);
						nativeList.AddRange(dynamicBuffer2.AsNativeArray());
					}
					if (bufferAccessor.Length != 0)
					{
						foreach (InstalledUpgrade installedUpgrade2 in bufferAccessor[i])
						{
							PrefabRef prefabRef3;
							DynamicBuffer<ServiceUpkeepData> dynamicBuffer3;
							if (!BuildingUtils.CheckOption(installedUpgrade2, BuildingOption.Inactive) && this.m_Prefabs.TryGetComponent(installedUpgrade2, out prefabRef3) && this.m_ServiceUpkeepDatas.TryGetBuffer(prefabRef3, out dynamicBuffer3))
							{
								this.AddStorageTargets(nativeArray, dynamicBuffer3);
								if (!this.m_ResourceConsumers.HasComponent(installedUpgrade2))
								{
									UpgradeUtils.CombineStats<ServiceUpkeepData>(nativeList, dynamicBuffer3);
								}
							}
						}
					}
					if (nativeArray3.Length != 0)
					{
						nativeArray3.ElementAt(i).m_ResourceAvailability = CityServiceUpkeepSystem.GetResourceAvailability(nativeList, dynamicBuffer, nativeArray);
					}
					if (bufferAccessor.Length != 0)
					{
						foreach (InstalledUpgrade installedUpgrade3 in bufferAccessor[i])
						{
							Game.Buildings.ResourceConsumer resourceConsumer;
							if (!BuildingUtils.CheckOption(installedUpgrade3, BuildingOption.Inactive) && this.m_ResourceConsumers.TryGetComponent(installedUpgrade3, out resourceConsumer))
							{
								PrefabRef prefabRef4;
								DynamicBuffer<ServiceUpkeepData> dynamicBuffer4;
								if (this.m_Prefabs.TryGetComponent(installedUpgrade3, out prefabRef4) && this.m_ServiceUpkeepDatas.TryGetBuffer(prefabRef4, out dynamicBuffer4))
								{
									NativeArray<ServiceUpkeepData> nativeArray4 = dynamicBuffer4.AsNativeArray();
									nativeList.CopyFrom(in nativeArray4);
									resourceConsumer.m_ResourceAvailability = CityServiceUpkeepSystem.GetResourceAvailability(nativeList, dynamicBuffer, nativeArray);
								}
								else
								{
									resourceConsumer.m_ResourceAvailability = byte.MaxValue;
								}
								this.m_ResourceConsumers[installedUpgrade3] = resourceConsumer;
							}
						}
					}
				}
			}

			// Token: 0x0600656C RID: 25964 RVA: 0x0035BBB0 File Offset: 0x00359DB0
			private void ProcessAddition(Entity prefab, DynamicBuffer<Resources> resources)
			{
				DynamicBuffer<InitialResourceData> dynamicBuffer;
				if (this.m_InitialResourceDatas.TryGetBuffer(prefab, out dynamicBuffer))
				{
					foreach (InitialResourceData initialResourceData in dynamicBuffer)
					{
                        Resource resource = initialResourceData.m_Value.m_Resource;
                        if (m_RealisticStorage)
                            continue;
                        EconomyUtils.AddResources(initialResourceData.m_Value.m_Resource, initialResourceData.m_Value.m_Amount, resources);
					}
				}
			}

			// Token: 0x0600656D RID: 25965 RVA: 0x0035BC28 File Offset: 0x00359E28
			private void AddStorageTargets(NativeArray<int> storageTargets, DynamicBuffer<ServiceUpkeepData> upkeeps)
			{
				foreach (ServiceUpkeepData serviceUpkeepData in upkeeps)
				{
					if (EconomyUtils.IsResourceHasWeight(serviceUpkeepData.m_Upkeep.m_Resource, this.m_ResourcePrefabs, ref this.m_ResourceDatas))
					{
						ref NativeArray<int> ptr = ref storageTargets;
						int resourceIndex = EconomyUtils.GetResourceIndex(serviceUpkeepData.m_Upkeep.m_Resource);
						ptr[resourceIndex] += serviceUpkeepData.m_Upkeep.m_Amount;
					}
				}
			}

			// Token: 0x0600656E RID: 25966 RVA: 0x0035BCBC File Offset: 0x00359EBC
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x04008E3E RID: 36414
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> m_PrefabType;

			// Token: 0x04008E3F RID: 36415
			[ReadOnly]
			public BufferTypeHandle<InstalledUpgrade> m_InstalledUpgradeType;

			// Token: 0x04008E40 RID: 36416
			[ReadOnly]
			public ComponentTypeHandle<Created> m_CreatedType;

			// Token: 0x04008E41 RID: 36417
			public BufferTypeHandle<Resources> m_ResourcesType;

			// Token: 0x04008E42 RID: 36418
			public ComponentTypeHandle<Game.Buildings.ResourceConsumer> m_ResourceConsumerType;

			// Token: 0x04008E43 RID: 36419
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_Prefabs;

			// Token: 0x04008E44 RID: 36420
			[ReadOnly]
			public ComponentLookup<ResourceData> m_ResourceDatas;

			// Token: 0x04008E45 RID: 36421
			[ReadOnly]
			public BufferLookup<InitialResourceData> m_InitialResourceDatas;

			// Token: 0x04008E46 RID: 36422
			[ReadOnly]
			public BufferLookup<ServiceUpkeepData> m_ServiceUpkeepDatas;

			// Token: 0x04008E47 RID: 36423
			[ReadOnly]
			public ComponentLookup<Created> m_CreatedDatas;

			// Token: 0x04008E48 RID: 36424
			[NativeDisableContainerSafetyRestriction]
			public ComponentLookup<Game.Buildings.ResourceConsumer> m_ResourceConsumers;

			// Token: 0x04008E49 RID: 36425
			[ReadOnly]
			public ResourcePrefabs m_ResourcePrefabs;
		}

		// Token: 0x020014A8 RID: 5288
		private struct TypeHandle
		{
			// Token: 0x0600656F RID: 25967 RVA: 0x0035BCCC File Offset: 0x00359ECC
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle = state.GetComponentTypeHandle<PrefabRef>(true);
				this.__Game_Buildings_InstalledUpgrade_RO_BufferTypeHandle = state.GetBufferTypeHandle<InstalledUpgrade>(true);
				this.__Game_Common_Created_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Created>(true);
				this.__Game_Economy_Resources_RW_BufferTypeHandle = state.GetBufferTypeHandle<Resources>(false);
				this.__Game_Buildings_ResourceConsumer_RW_ComponentTypeHandle = state.GetComponentTypeHandle<Game.Buildings.ResourceConsumer>(false);
				this.__Game_Prefabs_PrefabRef_RO_ComponentLookup = state.GetComponentLookup<PrefabRef>(true);
				this.__Game_Prefabs_ResourceData_RO_ComponentLookup = state.GetComponentLookup<ResourceData>(true);
				this.__Game_Prefabs_InitialResourceData_RO_BufferLookup = state.GetBufferLookup<InitialResourceData>(true);
				this.__Game_Prefabs_ServiceUpkeepData_RO_BufferLookup = state.GetBufferLookup<ServiceUpkeepData>(true);
				this.__Game_Buildings_ResourceConsumer_RW_ComponentLookup = state.GetComponentLookup<Game.Buildings.ResourceConsumer>(false);
				this.__Game_Common_Created_RO_ComponentLookup = state.GetComponentLookup<Created>(true);
			}

			// Token: 0x04008E4A RID: 36426
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentTypeHandle;

			// Token: 0x04008E4B RID: 36427
			[ReadOnly]
			public BufferTypeHandle<InstalledUpgrade> __Game_Buildings_InstalledUpgrade_RO_BufferTypeHandle;

			// Token: 0x04008E4C RID: 36428
			[ReadOnly]
			public ComponentTypeHandle<Created> __Game_Common_Created_RO_ComponentTypeHandle;

			// Token: 0x04008E4D RID: 36429
			public BufferTypeHandle<Resources> __Game_Economy_Resources_RW_BufferTypeHandle;

			// Token: 0x04008E4E RID: 36430
			public ComponentTypeHandle<Game.Buildings.ResourceConsumer> __Game_Buildings_ResourceConsumer_RW_ComponentTypeHandle;

			// Token: 0x04008E4F RID: 36431
			[ReadOnly]
			public ComponentLookup<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentLookup;

			// Token: 0x04008E50 RID: 36432
			[ReadOnly]
			public ComponentLookup<ResourceData> __Game_Prefabs_ResourceData_RO_ComponentLookup;

			// Token: 0x04008E51 RID: 36433
			[ReadOnly]
			public BufferLookup<InitialResourceData> __Game_Prefabs_InitialResourceData_RO_BufferLookup;

			// Token: 0x04008E52 RID: 36434
			[ReadOnly]
			public BufferLookup<ServiceUpkeepData> __Game_Prefabs_ServiceUpkeepData_RO_BufferLookup;

			// Token: 0x04008E53 RID: 36435
			public ComponentLookup<Game.Buildings.ResourceConsumer> __Game_Buildings_ResourceConsumer_RW_ComponentLookup;

			// Token: 0x04008E54 RID: 36436
			[ReadOnly]
			public ComponentLookup<Created> __Game_Common_Created_RO_ComponentLookup;
		}
	}
}

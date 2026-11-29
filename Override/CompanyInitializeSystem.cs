using System;
using System.Runtime.CompilerServices;
using Game.Buildings;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Entities.Internal;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Scripting;
using Game;

namespace BitulaMod.Override
{
	// Token: 0x020022EF RID: 8943
	public partial class CompanyInitializeSystem : GameSystemBase
	{
		// Token: 0x060096E9 RID: 38633 RVA: 0x005557D0 File Offset: 0x005539D0
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_ResourceSystem = base.World.GetOrCreateSystemManaged<ResourceSystem>();
			this.m_PropertyProcessingSystem = base.World.GetOrCreateSystemManaged<PropertyProcessingSystem>();
			this.m_CreatedGroup = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadWrite<CompanyData>(),
				ComponentType.ReadWrite<Profitability>(),
				ComponentType.ReadOnly<PrefabRef>(),
				ComponentType.ReadOnly<Created>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>()
			});
			base.RequireForUpdate(this.m_CreatedGroup);
			base.RequireForUpdate<EconomyParameterData>();
		}

		// Token: 0x060096EA RID: 38634 RVA: 0x00555874 File Offset: 0x00553A74
		[Preserve]
		protected override void OnUpdate()
		{
			CompanyInitializeSystem.InitializeCompanyJob initializeCompanyJob = default(CompanyInitializeSystem.InitializeCompanyJob);
			initializeCompanyJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle,ref base.CheckedStateRef);
			initializeCompanyJob.m_PrefabRefType = InternalCompilerInterface.GetComponentTypeHandle<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle,ref base.CheckedStateRef);
			initializeCompanyJob.m_ProcessingCompanyType = InternalCompilerInterface.GetComponentTypeHandle<Game.Companies.ProcessingCompany>(ref this.__TypeHandle.__Game_Companies_ProcessingCompany_RO_ComponentTypeHandle,ref base.CheckedStateRef);
			initializeCompanyJob.m_ExtractionCompanyType = InternalCompilerInterface.GetComponentTypeHandle<Game.Companies.ExtractorCompany>(ref this.__TypeHandle.__Game_Companies_ExtractorCompany_RO_ComponentTypeHandle,ref base.CheckedStateRef);
			initializeCompanyJob.m_CompanyType = InternalCompilerInterface.GetComponentTypeHandle<CompanyData>(ref this.__TypeHandle.__Game_Companies_CompanyData_RW_ComponentTypeHandle,ref base.CheckedStateRef);
			initializeCompanyJob.m_ProfitabilityType = InternalCompilerInterface.GetComponentTypeHandle<Profitability>(ref this.__TypeHandle.__Game_Companies_Profitability_RW_ComponentTypeHandle,ref base.CheckedStateRef);
			initializeCompanyJob.m_ResourcesType = InternalCompilerInterface.GetBufferTypeHandle<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferTypeHandle,ref base.CheckedStateRef);
			initializeCompanyJob.m_ServiceAvailableType = InternalCompilerInterface.GetComponentTypeHandle<ServiceAvailable>(ref this.__TypeHandle.__Game_Companies_ServiceAvailable_RW_ComponentTypeHandle,ref base.CheckedStateRef);
			initializeCompanyJob.m_LodgingProviderType = InternalCompilerInterface.GetComponentTypeHandle<LodgingProvider>(ref this.__TypeHandle.__Game_Companies_LodgingProvider_RW_ComponentTypeHandle,ref base.CheckedStateRef);
			initializeCompanyJob.m_Brands = InternalCompilerInterface.GetBufferLookup<CompanyBrandElement>(ref this.__TypeHandle.__Game_Prefabs_CompanyBrandElement_RO_BufferLookup,ref base.CheckedStateRef);
			initializeCompanyJob.m_ProcessDatas = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup,ref base.CheckedStateRef);
			initializeCompanyJob.m_ServiceCompanyDatas = InternalCompilerInterface.GetComponentLookup<ServiceCompanyData>(ref this.__TypeHandle.__Game_Companies_ServiceCompanyData_RO_ComponentLookup,ref base.CheckedStateRef);
			initializeCompanyJob.m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup,ref base.CheckedStateRef);
			initializeCompanyJob.m_PropertyRenters = InternalCompilerInterface.GetComponentLookup<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentLookup,ref base.CheckedStateRef);
			initializeCompanyJob.m_ResourcePrefabs = this.m_ResourceSystem.GetPrefabs();
			initializeCompanyJob.m_RandomSeed = RandomSeed.Next();
            initializeCompanyJob.m_RealisticStorage = Mod.Settings.RealisticStorage;
            initializeCompanyJob.m_EconomyParameters = this.__query_1030701298_0.GetSingleton<EconomyParameterData>();
			JobHandle jobHandle;
			initializeCompanyJob.m_RentActionQueue = this.m_PropertyProcessingSystem.GetRentActionQueue(out jobHandle).AsParallelWriter();
			CompanyInitializeSystem.InitializeCompanyJob initializeCompanyJob2 = initializeCompanyJob;
			base.Dependency = initializeCompanyJob2.ScheduleParallel(this.m_CreatedGroup, JobHandle.CombineDependencies(base.Dependency, jobHandle));
			this.m_PropertyProcessingSystem.AddWriter(base.Dependency);
			this.m_ResourceSystem.AddPrefabsReader(base.Dependency);
		}

		// Token: 0x060096EB RID: 38635 RVA: 0x00555AB0 File Offset: 0x00553CB0
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			this.__query_1030701298_0 = entityQueryBuilder.WithAll<EconomyParameterData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			entityQueryBuilder.Dispose();
		}

		// Token: 0x060096EC RID: 38636 RVA: 0x00555AF9 File Offset: 0x00553CF9
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x060096ED RID: 38637 RVA: 0x00006FBB File Offset: 0x000051BB
		[Preserve]
		public CompanyInitializeSystem()
		{
		}

		// Token: 0x0401009E RID: 65694
		private ResourceSystem m_ResourceSystem;

		// Token: 0x0401009F RID: 65695
		private PropertyProcessingSystem m_PropertyProcessingSystem;

		// Token: 0x040100A0 RID: 65696
		private EntityQuery m_CreatedGroup;

		// Token: 0x040100A1 RID: 65697
		private CompanyInitializeSystem.TypeHandle __TypeHandle;

		// Token: 0x040100A2 RID: 65698
		private EntityQuery __query_1030701298_0;

		// Token: 0x020022F0 RID: 8944
		[BurstCompile]
		private struct InitializeCompanyJob : IJobChunk
		{
            // Token: 0x060096EE RID: 38638 RVA: 0x00555B20 File Offset: 0x00553D20
            public bool m_RealisticStorage;
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				NativeArray<PrefabRef> nativeArray2 = chunk.GetNativeArray<PrefabRef>(ref this.m_PrefabRefType);
				NativeArray<CompanyData> nativeArray3 = chunk.GetNativeArray<CompanyData>(ref this.m_CompanyType);
				NativeArray<Profitability> nativeArray4 = chunk.GetNativeArray<Profitability>(ref this.m_ProfitabilityType);
				BufferAccessor<Resources> bufferAccessor = chunk.GetBufferAccessor<Resources>(ref this.m_ResourcesType);
				NativeArray<ServiceAvailable> nativeArray5 = chunk.GetNativeArray<ServiceAvailable>(ref this.m_ServiceAvailableType);
				NativeArray<LodgingProvider> nativeArray6 = chunk.GetNativeArray<LodgingProvider>(ref this.m_LodgingProviderType);
				bool flag = nativeArray5.Length != 0;
				bool flag2 = chunk.Has<Game.Companies.ProcessingCompany>(ref this.m_ProcessingCompanyType);
				bool flag3 = chunk.Has<Game.Companies.ExtractorCompany>(ref this.m_ExtractionCompanyType);
				for (int i = 0; i < chunk.Count; i++)
				{
					Entity entity = nativeArray[i];
					Entity prefab = nativeArray2[i].m_Prefab;
					Unity.Mathematics.Random random = this.m_RandomSeed.GetRandom(entity.Index);
					DynamicBuffer<CompanyBrandElement> dynamicBuffer = this.m_Brands[prefab];
					Entity entity2 = ((dynamicBuffer.Length != 0) ? dynamicBuffer[random.NextInt(dynamicBuffer.Length)].m_Brand : Entity.Null);
					nativeArray3[i] = new CompanyData
					{
						m_RandomSeed = random,
						m_Brand = entity2
					};
					nativeArray4[i] = new Profitability
					{
						m_Profitability = 127
					};
					if (flag)
					{
						ServiceCompanyData serviceCompanyData = this.m_ServiceCompanyDatas[prefab];
						nativeArray5[i] = new ServiceAvailable
						{
							m_ServiceAvailable = serviceCompanyData.m_MaxService / 2,
							m_MeanPriority = 0f
						};
					}
					if (flag2)
					{
						IndustrialProcessData industrialProcessData = this.m_ProcessDatas[prefab];
						DynamicBuffer<Resources> dynamicBuffer2 = bufferAccessor[i];
						if (flag)
						{
							this.AddStartingResources(dynamicBuffer2, industrialProcessData.m_Input1.m_Resource, 3000);
							this.AddStartingResources(dynamicBuffer2, industrialProcessData.m_Input2.m_Resource, 3000);
						}
						else
						{
							this.AddStartingResources(dynamicBuffer2, industrialProcessData.m_Input1.m_Resource, 15000);
							this.AddStartingResources(dynamicBuffer2, industrialProcessData.m_Input2.m_Resource, 15000);
							bool flag4 = EconomyUtils.IsResourceHasWeight(industrialProcessData.m_Output.m_Resource, this.m_ResourcePrefabs, ref this.m_ResourceDatas);
							if (!flag3)
							{
								this.AddStartingResources(dynamicBuffer2, industrialProcessData.m_Output.m_Resource, flag4 ? 1000 : 0);
							}
							else
							{
								float num = 1000f * EconomyUtils.GetIndustrialPrice(industrialProcessData.m_Output.m_Resource, this.m_ResourcePrefabs, ref this.m_ResourceDatas);
								EconomyUtils.AddResources(Resource.Money, (int)num, dynamicBuffer2);
							}
						}
					}
					if (this.m_PropertyRenters.HasComponent(entity) && this.m_PropertyRenters[entity].m_Property != Entity.Null)
					{
						this.m_RentActionQueue.Enqueue(new RentAction
						{
							m_Property = this.m_PropertyRenters[entity].m_Property,
							m_Renter = entity
						});
					}
				}
				for (int j = 0; j < nativeArray6.Length; j++)
				{
					nativeArray6[j] = new LodgingProvider
					{
						m_FreeRooms = 0,
						m_Price = -1
					};
				}
			}

            // Token: 0x060096EF RID: 38639 RVA: 0x00555E60 File Offset: 0x00554060
            private void AddStartingResources(DynamicBuffer<Resources> buffer, Resource resource, int amount) {
                if (m_RealisticStorage)
                    return;

                if (resource != Resource.NoResource) {
                    int num = (int)math.round((float)amount * EconomyUtils.GetIndustrialPrice(resource, this.m_ResourcePrefabs, ref this.m_ResourceDatas));

                    EconomyUtils.AddResources(resource, amount, buffer);
                    EconomyUtils.AddResources(Resource.Money, -num, buffer);
                }
            }

            // Token: 0x060096F0 RID: 38640 RVA: 0x00555EA0 File Offset: 0x005540A0
            void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x040100A3 RID: 65699
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x040100A4 RID: 65700
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> m_PrefabRefType;

			// Token: 0x040100A5 RID: 65701
			[ReadOnly]
			public ComponentTypeHandle<Game.Companies.ProcessingCompany> m_ProcessingCompanyType;

			// Token: 0x040100A6 RID: 65702
			[ReadOnly]
			public ComponentTypeHandle<Game.Companies.ExtractorCompany> m_ExtractionCompanyType;

			// Token: 0x040100A7 RID: 65703
			public ComponentTypeHandle<CompanyData> m_CompanyType;

			// Token: 0x040100A8 RID: 65704
			public ComponentTypeHandle<Profitability> m_ProfitabilityType;

			// Token: 0x040100A9 RID: 65705
			public BufferTypeHandle<Resources> m_ResourcesType;

			// Token: 0x040100AA RID: 65706
			public ComponentTypeHandle<ServiceAvailable> m_ServiceAvailableType;

			// Token: 0x040100AB RID: 65707
			public ComponentTypeHandle<LodgingProvider> m_LodgingProviderType;

			// Token: 0x040100AC RID: 65708
			[ReadOnly]
			public BufferLookup<CompanyBrandElement> m_Brands;

			// Token: 0x040100AD RID: 65709
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> m_ProcessDatas;

			// Token: 0x040100AE RID: 65710
			[ReadOnly]
			public ComponentLookup<ServiceCompanyData> m_ServiceCompanyDatas;

			// Token: 0x040100AF RID: 65711
			[ReadOnly]
			public ComponentLookup<ResourceData> m_ResourceDatas;

			// Token: 0x040100B0 RID: 65712
			[ReadOnly]
			public ComponentLookup<PropertyRenter> m_PropertyRenters;

			// Token: 0x040100B1 RID: 65713
			public EconomyParameterData m_EconomyParameters;

			// Token: 0x040100B2 RID: 65714
			public NativeQueue<RentAction>.ParallelWriter m_RentActionQueue;

			// Token: 0x040100B3 RID: 65715
			[ReadOnly]
			public ResourcePrefabs m_ResourcePrefabs;

			// Token: 0x040100B4 RID: 65716
			public RandomSeed m_RandomSeed;
		}

		// Token: 0x020022F1 RID: 8945
		private struct TypeHandle
		{
			// Token: 0x060096F1 RID: 38641 RVA: 0x00555EB0 File Offset: 0x005540B0
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle = state.GetComponentTypeHandle<PrefabRef>(true);
				this.__Game_Companies_ProcessingCompany_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Game.Companies.ProcessingCompany>(true);
				this.__Game_Companies_ExtractorCompany_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Game.Companies.ExtractorCompany>(true);
				this.__Game_Companies_CompanyData_RW_ComponentTypeHandle = state.GetComponentTypeHandle<CompanyData>(false);
				this.__Game_Companies_Profitability_RW_ComponentTypeHandle = state.GetComponentTypeHandle<Profitability>(false);
				this.__Game_Economy_Resources_RW_BufferTypeHandle = state.GetBufferTypeHandle<Resources>(false);
				this.__Game_Companies_ServiceAvailable_RW_ComponentTypeHandle = state.GetComponentTypeHandle<ServiceAvailable>(false);
				this.__Game_Companies_LodgingProvider_RW_ComponentTypeHandle = state.GetComponentTypeHandle<LodgingProvider>(false);
				this.__Game_Prefabs_CompanyBrandElement_RO_BufferLookup = state.GetBufferLookup<CompanyBrandElement>(true);
				this.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup = state.GetComponentLookup<IndustrialProcessData>(true);
				this.__Game_Companies_ServiceCompanyData_RO_ComponentLookup = state.GetComponentLookup<ServiceCompanyData>(true);
				this.__Game_Prefabs_ResourceData_RO_ComponentLookup = state.GetComponentLookup<ResourceData>(true);
				this.__Game_Buildings_PropertyRenter_RO_ComponentLookup = state.GetComponentLookup<PropertyRenter>(true);
			}

			// Token: 0x040100B5 RID: 65717
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			// Token: 0x040100B6 RID: 65718
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentTypeHandle;

			// Token: 0x040100B7 RID: 65719
			[ReadOnly]
			public ComponentTypeHandle<Game.Companies.ProcessingCompany> __Game_Companies_ProcessingCompany_RO_ComponentTypeHandle;

			// Token: 0x040100B8 RID: 65720
			[ReadOnly]
			public ComponentTypeHandle<Game.Companies.ExtractorCompany> __Game_Companies_ExtractorCompany_RO_ComponentTypeHandle;

			// Token: 0x040100B9 RID: 65721
			public ComponentTypeHandle<CompanyData> __Game_Companies_CompanyData_RW_ComponentTypeHandle;

			// Token: 0x040100BA RID: 65722
			public ComponentTypeHandle<Profitability> __Game_Companies_Profitability_RW_ComponentTypeHandle;

			// Token: 0x040100BB RID: 65723
			public BufferTypeHandle<Resources> __Game_Economy_Resources_RW_BufferTypeHandle;

			// Token: 0x040100BC RID: 65724
			public ComponentTypeHandle<ServiceAvailable> __Game_Companies_ServiceAvailable_RW_ComponentTypeHandle;

			// Token: 0x040100BD RID: 65725
			public ComponentTypeHandle<LodgingProvider> __Game_Companies_LodgingProvider_RW_ComponentTypeHandle;

			// Token: 0x040100BE RID: 65726
			[ReadOnly]
			public BufferLookup<CompanyBrandElement> __Game_Prefabs_CompanyBrandElement_RO_BufferLookup;

			// Token: 0x040100BF RID: 65727
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> __Game_Prefabs_IndustrialProcessData_RO_ComponentLookup;

			// Token: 0x040100C0 RID: 65728
			[ReadOnly]
			public ComponentLookup<ServiceCompanyData> __Game_Companies_ServiceCompanyData_RO_ComponentLookup;

			// Token: 0x040100C1 RID: 65729
			[ReadOnly]
			public ComponentLookup<ResourceData> __Game_Prefabs_ResourceData_RO_ComponentLookup;

			// Token: 0x040100C2 RID: 65730
			[ReadOnly]
			public ComponentLookup<PropertyRenter> __Game_Buildings_PropertyRenter_RO_ComponentLookup;
		}
	}
}

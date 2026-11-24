using System;
using System.Runtime.CompilerServices;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Prefabs;
using Game.Tools;
using Game.Zones;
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


namespace BitulaMod.Override
{
	// Token: 0x020017EB RID: 6123
	public partial class PropertyRenterSystem : GameSystemBase
	{
		// Token: 0x06007421 RID: 29729 RVA: 0x00419066 File Offset: 0x00417266
		public override int GetUpdateInterval(SystemUpdatePhase phase)
		{
			return 262144 / (PropertyRenterSystem.kUpdatesPerDay * 16);
		}

		// Token: 0x06007422 RID: 29730 RVA: 0x00419078 File Offset: 0x00417278
		public static int GetUpkeep(int level, float baseUpkeep, int lotSize, AreaType areaType, ref EconomyParameterData economyParameterData, bool isStorage = false)
		{
			if (areaType == AreaType.Residential)
			{
				return Mathf.RoundToInt(math.pow((float)level, economyParameterData.m_ResidentialUpkeepLevelExponent) * baseUpkeep * (float)lotSize);
			}
			float num = ((areaType == AreaType.Commercial) ? economyParameterData.m_CommercialUpkeepLevelExponent : ((areaType == AreaType.Industrial) ? economyParameterData.m_IndustrialUpkeepLevelExponent : 1f));
			return Mathf.RoundToInt(math.pow((float)level, num) * baseUpkeep * (float)lotSize * (isStorage ? 0.5f : 1f));
		}

		// Token: 0x06007423 RID: 29731 RVA: 0x0000317D File Offset: 0x0000137D
		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
		}

		// Token: 0x06007424 RID: 29732 RVA: 0x004190E8 File Offset: 0x004172E8
		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			if (reader.context.version >= Game.Version.taxRateArrayLength && reader.context.version < Game.Version.economyFix)
			{
				Entity entity;
				reader.Read(out entity);
			}
		}

		// Token: 0x06007425 RID: 29733 RVA: 0x00419148 File Offset: 0x00417348
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_EndFrameBarrier = base.World.GetOrCreateSystemManaged<EndFrameBarrier>();
			this.m_BuildingGroup = base.GetEntityQuery(new EntityQueryDesc[]
			{
				new EntityQueryDesc
				{
					All = new ComponentType[]
					{
						ComponentType.ReadOnly<Building>(),
						ComponentType.ReadOnly<Renter>(),
						ComponentType.ReadOnly<UpdateFrame>()
					},
					Any = new ComponentType[] { ComponentType.ReadWrite<BuildingCondition>() },
					None = new ComponentType[]
					{
						ComponentType.ReadOnly<Deleted>(),
						ComponentType.ReadOnly<Temp>()
					}
				}
			});
			this.m_MovingAwayHouseholdGroup = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadOnly<Household>(),
				ComponentType.ReadOnly<MovingAway>(),
				ComponentType.ReadOnly<PropertyRenter>()
			});
			this.m_RentEventArchetype = base.EntityManager.CreateArchetype(new ComponentType[]
			{
				ComponentType.ReadWrite<Game.Common.Event>(),
				ComponentType.ReadWrite<RentersUpdated>()
			});
			base.RequireForUpdate(this.m_BuildingGroup);
		}

		// Token: 0x06007426 RID: 29734 RVA: 0x002C1649 File Offset: 0x002BF849
		[Preserve]
		protected override void OnDestroy()
		{
			base.OnDestroy();
		}

		// Token: 0x06007427 RID: 29735 RVA: 0x0041927C File Offset: 0x0041747C
		[Preserve]
		protected override void OnUpdate()
		{
			uint updateFrame = SimulationUtils.GetUpdateFrame(this.m_SimulationSystem.frameIndex, PropertyRenterSystem.kUpdatesPerDay, 16);
			PropertyRenterSystem.RenterMovingAwayJob renterMovingAwayJob = default(PropertyRenterSystem.RenterMovingAwayJob);
			renterMovingAwayJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			renterMovingAwayJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter();
			JobHandle jobHandle = renterMovingAwayJob.Schedule(this.m_MovingAwayHouseholdGroup, base.Dependency);
			this.m_EndFrameBarrier.AddJobHandleForProducer(jobHandle);
			PropertyRenterSystem.PayRentJob payRentJob = default(PropertyRenterSystem.PayRentJob);
			payRentJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			payRentJob.m_RenterType = InternalCompilerInterface.GetBufferTypeHandle<Renter>(ref this.__TypeHandle.__Game_Buildings_Renter_RW_BufferTypeHandle, ref base.CheckedStateRef);
			payRentJob.m_PrefabType = InternalCompilerInterface.GetComponentTypeHandle<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			payRentJob.m_UpdateFrameType = base.GetSharedComponentTypeHandle<UpdateFrame>();
			payRentJob.m_PropertyRenters = InternalCompilerInterface.GetComponentLookup<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentLookup, ref base.CheckedStateRef);
			payRentJob.m_Resources = InternalCompilerInterface.GetBufferLookup<Game.Economy.Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferLookup, ref base.CheckedStateRef);
			payRentJob.m_BuildingProperties = InternalCompilerInterface.GetComponentLookup<BuildingPropertyData>(ref this.__TypeHandle.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup, ref base.CheckedStateRef);
			payRentJob.m_PropertiesOnMarket = InternalCompilerInterface.GetComponentLookup<PropertyOnMarket>(ref this.__TypeHandle.__Game_Buildings_PropertyOnMarket_RO_ComponentLookup, ref base.CheckedStateRef);
			payRentJob.m_Abandoned = InternalCompilerInterface.GetComponentLookup<Abandoned>(ref this.__TypeHandle.__Game_Buildings_Abandoned_RO_ComponentLookup, ref base.CheckedStateRef);
			payRentJob.m_Destroyed = InternalCompilerInterface.GetComponentLookup<Destroyed>(ref this.__TypeHandle.__Game_Common_Destroyed_RO_ComponentLookup, ref base.CheckedStateRef);
			payRentJob.m_Storages = InternalCompilerInterface.GetComponentLookup<Game.Companies.StorageCompany>(ref this.__TypeHandle.__Game_Companies_StorageCompany_RO_ComponentLookup, ref base.CheckedStateRef);
			payRentJob.m_RentEventArchetype = this.m_RentEventArchetype;
			payRentJob.m_RandomSeed = RandomSeed.Next();
			payRentJob.m_UpdateFrameIndex = updateFrame;
			payRentJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter();
            payRentJob.m_SmallCityFinance = SmallCity<SCCompanyFinance>.Create(ref base.CheckedStateRef);
            jobHandle = payRentJob.ScheduleParallel(this.m_BuildingGroup, jobHandle);
			this.m_EndFrameBarrier.AddJobHandleForProducer(jobHandle);
			base.Dependency = jobHandle;
		}

		// Token: 0x06007428 RID: 29736 RVA: 0x00419494 File Offset: 0x00417694
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			entityQueryBuilder.Dispose();
		}

		// Token: 0x06007429 RID: 29737 RVA: 0x004194B5 File Offset: 0x004176B5
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x0600742A RID: 29738 RVA: 0x00006FBB File Offset: 0x000051BB
		[Preserve]
		public PropertyRenterSystem()
		{
		}

		// Token: 0x0400B635 RID: 46645
		public static readonly int kUpdatesPerDay = 16;

		// Token: 0x0400B636 RID: 46646
		private SimulationSystem m_SimulationSystem;

		// Token: 0x0400B637 RID: 46647
		private EndFrameBarrier m_EndFrameBarrier;

		// Token: 0x0400B638 RID: 46648
		private EntityQuery m_BuildingGroup;

		// Token: 0x0400B639 RID: 46649
		private EntityQuery m_MovingAwayHouseholdGroup;

		// Token: 0x0400B63A RID: 46650
		private EntityArchetype m_RentEventArchetype;

		// Token: 0x0400B63B RID: 46651
		private PropertyRenterSystem.TypeHandle __TypeHandle;

		// Token: 0x020017EC RID: 6124
		[BurstCompile]
		private struct PayRentJob : IJobChunk
		{
            [NativeDisableParallelForRestriction]
            public SmallCity<SCCompanyFinance> m_SmallCityFinance;
            // Token: 0x0600742C RID: 29740 RVA: 0x004194E4 File Offset: 0x004176E4
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				if (chunk.GetSharedComponent<UpdateFrame>(this.m_UpdateFrameType).m_Index != this.m_UpdateFrameIndex)
				{
					return;
				}
				Unity.Mathematics.Random random = this.m_RandomSeed.GetRandom(1 + unfilteredChunkIndex);
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				NativeArray<PrefabRef> nativeArray2 = chunk.GetNativeArray<PrefabRef>(ref this.m_PrefabType);
				BufferAccessor<Renter> bufferAccessor = chunk.GetBufferAccessor<Renter>(ref this.m_RenterType);
				for (int i = 0; i < chunk.Count; i++)
				{
					DynamicBuffer<Renter> dynamicBuffer = bufferAccessor[i];
					Entity prefab = nativeArray2[i].m_Prefab;
					BuildingPropertyData buildingPropertyData = this.m_BuildingProperties[prefab];
					for (int j = 0; j < dynamicBuffer.Length; j++)
					{
						Entity renter = dynamicBuffer[j].m_Renter;
						if (this.m_PropertyRenters.HasComponent(renter))
						{
							PropertyRenter propertyRenter = this.m_PropertyRenters[renter];
							int num;
							if (this.m_Storages.HasComponent(renter))
							{
								num = EconomyUtils.GetResources(Resource.Money, this.m_Resources[renter]);
							}
							else
							{
								num = MathUtils.RoundToIntRandom(ref random, (float)propertyRenter.m_Rent * 1f / (float)PropertyRenterSystem.kUpdatesPerDay);
							}
							EconomyUtils.AddResources(Resource.Money, -num, this.m_Resources[renter]);
                            m_SmallCityFinance.Get().AddRent(renter, num);
                        }
					}
					bool flag = !this.m_Abandoned.HasComponent(nativeArray[i]) && !this.m_Destroyed.HasComponent(nativeArray[i]);
					bool flag2 = false;
					for (int k = dynamicBuffer.Length - 1; k >= 0; k--)
					{
						Entity renter2 = dynamicBuffer[k].m_Renter;
						if (!this.m_PropertyRenters.HasComponent(renter2))
						{
							dynamicBuffer.RemoveAt(k);
							flag2 = true;
						}
					}
					if (dynamicBuffer.Length < buildingPropertyData.CountProperties() && !this.m_PropertiesOnMarket.HasComponent(nativeArray[i]) && flag && !chunk.Has<Signature>())
					{
						this.m_CommandBuffer.AddComponent<PropertyToBeOnMarket>(unfilteredChunkIndex, nativeArray[i], default(PropertyToBeOnMarket));
					}
					int num2 = buildingPropertyData.CountProperties();
					while ((dynamicBuffer.Length > 0 && !flag) || dynamicBuffer.Length > num2)
					{
						Entity renter3 = dynamicBuffer[dynamicBuffer.Length - 1].m_Renter;
						if (this.m_PropertyRenters.HasComponent(renter3))
						{
							this.m_CommandBuffer.RemoveComponent<PropertyRenter>(unfilteredChunkIndex, renter3);
						}
						dynamicBuffer.RemoveAt(dynamicBuffer.Length - 1);
						flag2 = true;
					}
					if (flag2)
					{
						Entity entity = this.m_CommandBuffer.CreateEntity(unfilteredChunkIndex, this.m_RentEventArchetype);
						this.m_CommandBuffer.SetComponent<RentersUpdated>(unfilteredChunkIndex, entity, new RentersUpdated(nativeArray[i]));
					}
				}
			}

			// Token: 0x0600742D RID: 29741 RVA: 0x0041979A File Offset: 0x0041799A
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400B63C RID: 46652
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400B63D RID: 46653
			public BufferTypeHandle<Renter> m_RenterType;

			// Token: 0x0400B63E RID: 46654
			[ReadOnly]
			public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

			// Token: 0x0400B63F RID: 46655
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> m_PrefabType;

			// Token: 0x0400B640 RID: 46656
			[ReadOnly]
			public ComponentLookup<PropertyRenter> m_PropertyRenters;

			// Token: 0x0400B641 RID: 46657
			[NativeDisableParallelForRestriction]
			public BufferLookup<Game.Economy.Resources> m_Resources;

			// Token: 0x0400B642 RID: 46658
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> m_BuildingProperties;

			// Token: 0x0400B643 RID: 46659
			[ReadOnly]
			public ComponentLookup<PropertyOnMarket> m_PropertiesOnMarket;

			// Token: 0x0400B644 RID: 46660
			[ReadOnly]
			public ComponentLookup<Abandoned> m_Abandoned;

			// Token: 0x0400B645 RID: 46661
			[ReadOnly]
			public ComponentLookup<Destroyed> m_Destroyed;

			// Token: 0x0400B646 RID: 46662
			[ReadOnly]
			public ComponentLookup<Game.Companies.StorageCompany> m_Storages;

			// Token: 0x0400B647 RID: 46663
			public RandomSeed m_RandomSeed;

			// Token: 0x0400B648 RID: 46664
			public uint m_UpdateFrameIndex;

			// Token: 0x0400B649 RID: 46665
			[ReadOnly]
			public EntityArchetype m_RentEventArchetype;

			// Token: 0x0400B64A RID: 46666
			public EntityCommandBuffer.ParallelWriter m_CommandBuffer;
		}

		// Token: 0x020017ED RID: 6125
		[BurstCompile]
		private struct RenterMovingAwayJob : IJobChunk
		{
			// Token: 0x0600742E RID: 29742 RVA: 0x004197A8 File Offset: 0x004179A8
			public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				for (int i = 0; i < nativeArray.Length; i++)
				{
					Entity entity = nativeArray[i];
					this.m_CommandBuffer.RemoveComponent<PropertyRenter>(unfilteredChunkIndex, entity);
				}
			}

			// Token: 0x0600742F RID: 29743 RVA: 0x004197EA File Offset: 0x004179EA
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400B64B RID: 46667
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400B64C RID: 46668
			public EntityCommandBuffer.ParallelWriter m_CommandBuffer;
		}

		// Token: 0x020017EE RID: 6126
		private struct TypeHandle
		{
			// Token: 0x06007430 RID: 29744 RVA: 0x004197F8 File Offset: 0x004179F8
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Buildings_Renter_RW_BufferTypeHandle = state.GetBufferTypeHandle<Renter>(false);
				this.__Game_Prefabs_PrefabRef_RO_ComponentTypeHandle = state.GetComponentTypeHandle<PrefabRef>(true);
				this.__Game_Buildings_PropertyRenter_RO_ComponentLookup = state.GetComponentLookup<PropertyRenter>(true);
				this.__Game_Economy_Resources_RW_BufferLookup = state.GetBufferLookup<Game.Economy.Resources>(false);
				this.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup = state.GetComponentLookup<BuildingPropertyData>(true);
				this.__Game_Buildings_PropertyOnMarket_RO_ComponentLookup = state.GetComponentLookup<PropertyOnMarket>(true);
				this.__Game_Buildings_Abandoned_RO_ComponentLookup = state.GetComponentLookup<Abandoned>(true);
				this.__Game_Common_Destroyed_RO_ComponentLookup = state.GetComponentLookup<Destroyed>(true);
				this.__Game_Companies_StorageCompany_RO_ComponentLookup = state.GetComponentLookup<Game.Companies.StorageCompany>(true);
			}

			// Token: 0x0400B64D RID: 46669
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			// Token: 0x0400B64E RID: 46670
			public BufferTypeHandle<Renter> __Game_Buildings_Renter_RW_BufferTypeHandle;

			// Token: 0x0400B64F RID: 46671
			[ReadOnly]
			public ComponentTypeHandle<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentTypeHandle;

			// Token: 0x0400B650 RID: 46672
			[ReadOnly]
			public ComponentLookup<PropertyRenter> __Game_Buildings_PropertyRenter_RO_ComponentLookup;

			// Token: 0x0400B651 RID: 46673
			public BufferLookup<Game.Economy.Resources> __Game_Economy_Resources_RW_BufferLookup;

			// Token: 0x0400B652 RID: 46674
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> __Game_Prefabs_BuildingPropertyData_RO_ComponentLookup;

			// Token: 0x0400B653 RID: 46675
			[ReadOnly]
			public ComponentLookup<PropertyOnMarket> __Game_Buildings_PropertyOnMarket_RO_ComponentLookup;

			// Token: 0x0400B654 RID: 46676
			[ReadOnly]
			public ComponentLookup<Abandoned> __Game_Buildings_Abandoned_RO_ComponentLookup;

			// Token: 0x0400B655 RID: 46677
			[ReadOnly]
			public ComponentLookup<Destroyed> __Game_Common_Destroyed_RO_ComponentLookup;

			// Token: 0x0400B656 RID: 46678
			[ReadOnly]
			public ComponentLookup<Game.Companies.StorageCompany> __Game_Companies_StorageCompany_RO_ComponentLookup;
		}
	}
}

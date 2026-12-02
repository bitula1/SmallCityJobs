using System;
using System.Runtime.CompilerServices;
using Colossal.Entities;
using Colossal.Mathematics;
using Game.Areas;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Objects;
using Game.Prefabs;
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
using Game.Simulation;
using BitulaMod.SmallCity;
using BitulaMod.Config;

namespace BitualaMod.Override
{
	// Token: 0x02001803 RID: 6147
	public partial class UtilityFeeSystem : GameSystemBase
	{
		// Token: 0x060074CC RID: 29900 RVA: 0x003B959F File Offset: 0x003B779F
		public override int GetUpdateInterval(SystemUpdatePhase phase)
		{
			return 128;
		}

		// Token: 0x060074CD RID: 29901 RVA: 0x0041E1BC File Offset: 0x0041C3BC
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_CitySystem = base.World.GetOrCreateSystemManaged<CitySystem>();
			this.m_ServiceFeeSystem = base.World.GetOrCreateSystemManaged<ServiceFeeSystem>();
			this.m_ConsumerGroup = base.GetEntityQuery(new EntityQueryDesc[]
			{
				new EntityQueryDesc
				{
					All = new ComponentType[]
					{
						ComponentType.ReadOnly<Building>(),
						ComponentType.ReadOnly<Renter>(),
						ComponentType.ReadOnly<UpdateFrame>()
					},
					Any = new ComponentType[]
					{
						ComponentType.ReadOnly<ElectricityConsumer>(),
						ComponentType.ReadOnly<WaterConsumer>()
					},
					None = new ComponentType[]
					{
						ComponentType.ReadOnly<Deleted>(),
						ComponentType.ReadOnly<Temp>()
					}
				}
			});
			this.m_GarbageProducerGroup = base.GetEntityQuery(new EntityQueryDesc[]
			{
				new EntityQueryDesc
				{
					All = new ComponentType[]
					{
						ComponentType.ReadOnly<Building>(),
						ComponentType.ReadOnly<Renter>(),
						ComponentType.ReadOnly<GarbageProducer>(),
						ComponentType.ReadOnly<PrefabRef>(),
						ComponentType.ReadOnly<UpdateFrame>()
					},
					None = new ComponentType[]
					{
						ComponentType.ReadOnly<Deleted>(),
						ComponentType.ReadOnly<Destroyed>(),
						ComponentType.ReadOnly<Temp>()
					}
				}
			});
			this.m_GarbageFacilityQuery = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadOnly<Game.Buildings.GarbageFacility>(),
				ComponentType.Exclude<Game.Objects.OutsideConnection>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Destroyed>(),
				ComponentType.Exclude<Temp>()
			});
		}

		// Token: 0x060074CE RID: 29902 RVA: 0x0041E378 File Offset: 0x0041C578
		[Preserve]
		protected override void OnUpdate()
		{
			uint updateFrame = SimulationUtils.GetUpdateFrame(this.m_SimulationSystem.frameIndex, 128, 16);
			JobHandle jobHandle;
			NativeQueue<ServiceFeeSystem.FeeEvent>.ParallelWriter parallelWriter = this.m_ServiceFeeSystem.GetFeeQueue(out jobHandle).AsParallelWriter();
			UtilityFeeSystem.SellUtilitiesJob sellUtilitiesJob = default(UtilityFeeSystem.SellUtilitiesJob);
			sellUtilitiesJob.m_RenterType = InternalCompilerInterface.GetBufferTypeHandle<Renter>(ref this.__TypeHandle.__Game_Buildings_Renter_RO_BufferTypeHandle,ref base.CheckedStateRef);
			sellUtilitiesJob.m_ElectricityConsumerType = InternalCompilerInterface.GetComponentTypeHandle<ElectricityConsumer>(ref this.__TypeHandle.__Game_Buildings_ElectricityConsumer_RO_ComponentTypeHandle,ref base.CheckedStateRef);
			sellUtilitiesJob.m_WaterConsumerType = InternalCompilerInterface.GetComponentTypeHandle<WaterConsumer>(ref this.__TypeHandle.__Game_Buildings_WaterConsumer_RO_ComponentTypeHandle,ref base.CheckedStateRef);
			sellUtilitiesJob.m_UpdateFrameType = base.GetSharedComponentTypeHandle<UpdateFrame>();
			sellUtilitiesJob.m_Resources = InternalCompilerInterface.GetBufferLookup<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferLookup,ref base.CheckedStateRef);
			sellUtilitiesJob.m_Fees = InternalCompilerInterface.GetBufferLookup<ServiceFee>(ref this.__TypeHandle.__Game_City_ServiceFee_RO_BufferLookup,ref base.CheckedStateRef);
			sellUtilitiesJob.m_City = this.m_CitySystem.City;
			sellUtilitiesJob.m_UpdateFrameIndex = updateFrame;
			sellUtilitiesJob.m_FeeQueue = parallelWriter;
			sellUtilitiesJob.m_RandomSeed = RandomSeed.Next();
            sellUtilitiesJob.m_SmallCityFinance = SmallCity<SCCompanyFinance>.Create(ref base.CheckedStateRef);
            UtilityFeeSystem.SellUtilitiesJob sellUtilitiesJob2 = sellUtilitiesJob;
			base.Dependency = sellUtilitiesJob2.ScheduleParallel(this.m_ConsumerGroup, JobHandle.CombineDependencies(base.Dependency, jobHandle));
			GarbageParameterData garbageParameterData;
			if (this.__query_1254329806_0.TryGetSingleton<GarbageParameterData>(out garbageParameterData) && !base.EntityManager.HasEnabledComponent<Locked>(garbageParameterData.m_GarbageServicePrefab))
			{
				bool flag = false;
				NativeArray<Entity> nativeArray = this.m_GarbageFacilityQuery.ToEntityArray(Allocator.TempJob);
				for (int i = 0; i < nativeArray.Length; i++)
				{
					Building building;
					if (base.EntityManager.TryGetComponent(nativeArray[i], out building) && !BuildingUtils.CheckOption(building, BuildingOption.Inactive))
					{
						flag = true;
						break;
					}
				}
				nativeArray.Dispose();
				if (flag)
				{
					UtilityFeeSystem.ChargeGarbageFeeJob chargeGarbageFeeJob = default(UtilityFeeSystem.ChargeGarbageFeeJob);
					chargeGarbageFeeJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_RenterType = InternalCompilerInterface.GetBufferTypeHandle<Renter>(ref this.__TypeHandle.__Game_Buildings_Renter_RO_BufferTypeHandle,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_UpdateFrameType = base.GetSharedComponentTypeHandle<UpdateFrame>();
					chargeGarbageFeeJob.m_CurrentDistrictType = InternalCompilerInterface.GetComponentTypeHandle<CurrentDistrict>(ref this.__TypeHandle.__Game_Areas_CurrentDistrict_RO_ComponentTypeHandle,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_InstalledUpgradeType = InternalCompilerInterface.GetBufferTypeHandle<InstalledUpgrade>(ref this.__TypeHandle.__Game_Buildings_InstalledUpgrade_RO_BufferTypeHandle,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Citizens = InternalCompilerInterface.GetComponentLookup<Citizen>(ref this.__TypeHandle.__Game_Citizens_Citizen_RO_ComponentLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_ConsumptionDatas = InternalCompilerInterface.GetComponentLookup<ConsumptionData>(ref this.__TypeHandle.__Game_Prefabs_ConsumptionData_RO_ComponentLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_SpawnableDatas = InternalCompilerInterface.GetComponentLookup<SpawnableBuildingData>(ref this.__TypeHandle.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_ZoneDatas = InternalCompilerInterface.GetComponentLookup<ZoneData>(ref this.__TypeHandle.__Game_Prefabs_ZoneData_RO_ComponentLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_HomelessHousehold = InternalCompilerInterface.GetComponentLookup<HomelessHousehold>(ref this.__TypeHandle.__Game_Citizens_HomelessHousehold_RO_ComponentLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Storages = InternalCompilerInterface.GetComponentLookup<Game.Companies.StorageCompany>(ref this.__TypeHandle.__Game_Companies_StorageCompany_RO_ComponentLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_BuildingPropertyDatas = InternalCompilerInterface.GetComponentLookup<BuildingPropertyData>(ref this.__TypeHandle.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_HouseholdCitizens = InternalCompilerInterface.GetBufferLookup<HouseholdCitizen>(ref this.__TypeHandle.__Game_Citizens_HouseholdCitizen_RO_BufferLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Employees = InternalCompilerInterface.GetBufferLookup<Employee>(ref this.__TypeHandle.__Game_Companies_Employee_RO_BufferLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Renters = InternalCompilerInterface.GetBufferLookup<Renter>(ref this.__TypeHandle.__Game_Buildings_Renter_RO_BufferLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Students = InternalCompilerInterface.GetBufferLookup<Game.Buildings.Student>(ref this.__TypeHandle.__Game_Buildings_Student_RO_BufferLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Occupants = InternalCompilerInterface.GetBufferLookup<Occupant>(ref this.__TypeHandle.__Game_Buildings_Occupant_RO_BufferLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Patients = InternalCompilerInterface.GetBufferLookup<Patient>(ref this.__TypeHandle.__Game_Buildings_Patient_RO_BufferLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Resources = InternalCompilerInterface.GetBufferLookup<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_DistrictModifiers = InternalCompilerInterface.GetBufferLookup<DistrictModifier>(ref this.__TypeHandle.__Game_Areas_DistrictModifier_RO_BufferLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_CityModifiers = InternalCompilerInterface.GetBufferLookup<CityModifier>(ref this.__TypeHandle.__Game_City_CityModifier_RO_BufferLookup,ref base.CheckedStateRef);
					chargeGarbageFeeJob.m_Fees = InternalCompilerInterface.GetBufferLookup<ServiceFee>(ref this.__TypeHandle.__Game_City_ServiceFee_RO_BufferLookup,ref base.CheckedStateRef);
                    chargeGarbageFeeJob.m_CurrentOverlayDistrictType = base.GetComponentTypeHandle<CurrentOverlayDistrict>(true);
                    chargeGarbageFeeJob.m_OverlayDistrictContext = OverlayDistrictContext.Create(this);
                    chargeGarbageFeeJob.m_City = this.m_CitySystem.City;
					chargeGarbageFeeJob.m_UpdateFrameIndex = updateFrame;
					chargeGarbageFeeJob.m_RandomSeed = RandomSeed.Next();
					chargeGarbageFeeJob.m_GarbageParameters = garbageParameterData;
					chargeGarbageFeeJob.m_EconomyParameters = this.__query_1254329806_1.GetSingleton<EconomyParameterData>();
                    chargeGarbageFeeJob.m_SmallCityFinance = SmallCity<SCCompanyFinance>.Create(ref base.CheckedStateRef);
                    chargeGarbageFeeJob.m_FeeQueue = parallelWriter;
					UtilityFeeSystem.ChargeGarbageFeeJob chargeGarbageFeeJob2 = chargeGarbageFeeJob;
					base.Dependency = chargeGarbageFeeJob2.ScheduleParallel(this.m_GarbageProducerGroup, base.Dependency);
				}
			}
			this.m_ServiceFeeSystem.AddQueueWriter(base.Dependency);
		}

		// Token: 0x060074CF RID: 29903 RVA: 0x0041E840 File Offset: 0x0041CA40
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			this.__query_1254329806_0 = entityQueryBuilder.WithAll<GarbageParameterData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			this.__query_1254329806_1 = entityQueryBuilder.WithAll<EconomyParameterData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			entityQueryBuilder.Dispose();
		}

		// Token: 0x060074D0 RID: 29904 RVA: 0x0041E8B1 File Offset: 0x0041CAB1
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x060074D1 RID: 29905 RVA: 0x00006FBB File Offset: 0x000051BB
		[Preserve]
		public UtilityFeeSystem()
		{
		}

		// Token: 0x0400B74C RID: 46924
		private const int kUpdatesPerDay = 128;

		// Token: 0x0400B74D RID: 46925
		private SimulationSystem m_SimulationSystem;

		// Token: 0x0400B74E RID: 46926
		private CitySystem m_CitySystem;

		// Token: 0x0400B74F RID: 46927
		private ServiceFeeSystem m_ServiceFeeSystem;

		// Token: 0x0400B750 RID: 46928
		private EntityQuery m_ConsumerGroup;

		// Token: 0x0400B751 RID: 46929
		private EntityQuery m_GarbageProducerGroup;

		// Token: 0x0400B752 RID: 46930
		private EntityQuery m_GarbageFacilityQuery;

		// Token: 0x0400B753 RID: 46931
		private UtilityFeeSystem.TypeHandle __TypeHandle;

		// Token: 0x0400B754 RID: 46932
		private EntityQuery __query_1254329806_0;

		// Token: 0x0400B755 RID: 46933
		private EntityQuery __query_1254329806_1;

		// Token: 0x02001804 RID: 6148
		[BurstCompile]
		private struct SellUtilitiesJob : IJobChunk
		{
            // Token: 0x060074D2 RID: 29906 RVA: 0x0041E8D8 File Offset: 0x0041CAD8
            public SmallCity<SCCompanyFinance> m_SmallCityFinance;
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				if (chunk.GetSharedComponent<UpdateFrame>(this.m_UpdateFrameType).m_Index != this.m_UpdateFrameIndex)
				{
					return;
				}
				Unity.Mathematics.Random random = this.m_RandomSeed.GetRandom(1 + unfilteredChunkIndex);
				random.NextUInt();
				NativeArray<ElectricityConsumer> nativeArray = chunk.GetNativeArray<ElectricityConsumer>(ref this.m_ElectricityConsumerType);
				NativeArray<WaterConsumer> nativeArray2 = chunk.GetNativeArray<WaterConsumer>(ref this.m_WaterConsumerType);
				BufferAccessor<Renter> bufferAccessor = chunk.GetBufferAccessor<Renter>(ref this.m_RenterType);
				bool flag = nativeArray.Length != 0;
				bool flag2 = nativeArray2.Length != 0;
				float fee = ServiceFeeSystem.GetFee(PlayerResource.Electricity, this.m_Fees[this.m_City]);
				float fee2 = ServiceFeeSystem.GetFee(PlayerResource.Water, this.m_Fees[this.m_City]);
				float3 @float = new float3(fee, fee2, fee2);
				float3 float2 = 0;
				for (int i = 0; i < chunk.Count; i++)
				{
					DynamicBuffer<Renter> dynamicBuffer = bufferAccessor[i];
					if (dynamicBuffer.Length > 0)
					{
						float3 float3 = new float3(flag ? ((float)nativeArray[i].m_FulfilledConsumption) : 0f, flag2 ? ((float)nativeArray2[i].m_FulfilledFresh) : 0f, flag2 ? ((float)nativeArray2[i].m_FulfilledSewage) : 0f);
						float3 /= 128f;
						float2 += float3;
						float num = math.csum(float3 * @float) / (float)dynamicBuffer.Length;
						foreach (Renter renter in dynamicBuffer)
						{
							DynamicBuffer<Resources> dynamicBuffer2;
							if (this.m_Resources.TryGetBuffer(renter.m_Renter, out dynamicBuffer2))
							{
								int num2 = MathUtils.RoundToIntRandom(ref random, num);
                                m_SmallCityFinance.Get().AddMoney(renter.m_Renter, num2, float3, @float, ref random, dynamicBuffer2);
                            }
						}
					}
				}
				float3 float4 = float2 * @float;
				this.EnqueueFeeEvent(PlayerResource.Electricity, float2.x, float4.x);
				this.EnqueueFeeEvent(PlayerResource.Water, float2.y, float4.y);
				this.EnqueueFeeEvent(PlayerResource.Sewage, float2.z, float4.z);
			}

			// Token: 0x060074D3 RID: 29907 RVA: 0x0041EB0C File Offset: 0x0041CD0C
			private void EnqueueFeeEvent(PlayerResource resource, float totalSold, float totalIncome)
			{
				this.m_FeeQueue.Enqueue(new ServiceFeeSystem.FeeEvent
				{
					m_Resource = resource,
					m_Amount = totalSold,
					m_Cost = totalIncome,
					m_Outside = false
				});
			}

			// Token: 0x060074D4 RID: 29908 RVA: 0x0041EB4D File Offset: 0x0041CD4D
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400B756 RID: 46934
			[ReadOnly]
			public ComponentTypeHandle<ElectricityConsumer> m_ElectricityConsumerType;

			// Token: 0x0400B757 RID: 46935
			[ReadOnly]
			public ComponentTypeHandle<WaterConsumer> m_WaterConsumerType;

			// Token: 0x0400B758 RID: 46936
			[ReadOnly]
			public BufferTypeHandle<Renter> m_RenterType;

			// Token: 0x0400B759 RID: 46937
			[ReadOnly]
			public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

			// Token: 0x0400B75A RID: 46938
			[NativeDisableParallelForRestriction]
			public BufferLookup<Resources> m_Resources;

			// Token: 0x0400B75B RID: 46939
			[ReadOnly]
			public BufferLookup<ServiceFee> m_Fees;

			// Token: 0x0400B75C RID: 46940
			public Entity m_City;

			// Token: 0x0400B75D RID: 46941
			public uint m_UpdateFrameIndex;

			// Token: 0x0400B75E RID: 46942
			public NativeQueue<ServiceFeeSystem.FeeEvent>.ParallelWriter m_FeeQueue;

			// Token: 0x0400B75F RID: 46943
			public RandomSeed m_RandomSeed;
		}

		// Token: 0x02001805 RID: 6149
		[BurstCompile]
		private struct ChargeGarbageFeeJob : IJobChunk
		{
            // Token: 0x060074D5 RID: 29909 RVA: 0x0041EB5C File Offset: 0x0041CD5C
            public SmallCity<SCCompanyFinance> m_SmallCityFinance;
            public OverlayDistrictContext m_OverlayDistrictContext;
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				if (chunk.GetSharedComponent<UpdateFrame>(this.m_UpdateFrameType).m_Index != this.m_UpdateFrameIndex)
				{
					return;
				}
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				BufferAccessor<Renter> bufferAccessor = chunk.GetBufferAccessor<Renter>(ref this.m_RenterType);
				NativeArray<CurrentDistrict> nativeArray2 = chunk.GetNativeArray<CurrentDistrict>(ref this.m_CurrentDistrictType);
				BufferAccessor<InstalledUpgrade> bufferAccessor2 = chunk.GetBufferAccessor<InstalledUpgrade>(ref this.m_InstalledUpgradeType);
				DynamicBuffer<CityModifier> dynamicBuffer = this.m_CityModifiers[this.m_City];
                NativeArray<CurrentOverlayDistrict> overlayDistricts = chunk.GetNativeArray(ref this.m_CurrentOverlayDistrictType);
                float fee = ServiceFeeSystem.GetFee(PlayerResource.Garbage, this.m_Fees[this.m_City]);
				float num = 0f;
				float num2 = 0f;
				Unity.Mathematics.Random random = this.m_RandomSeed.GetRandom(unfilteredChunkIndex);
				for (int i = 0; i < chunk.Count; i++)
				{
					Entity entity = nativeArray[i];
					DynamicBuffer<Renter> dynamicBuffer2 = bufferAccessor[i];
					if (dynamicBuffer2.Length != 0)
					{
						Entity prefab = this.m_Prefabs[entity].m_Prefab;
						ConsumptionData consumptionData;
						this.m_ConsumptionDatas.TryGetComponent(prefab, out consumptionData);
						if (bufferAccessor2.Length != 0)
						{
							UpgradeUtils.CombineStats<ConsumptionData>(ref consumptionData, bufferAccessor2[i], ref this.m_Prefabs, ref this.m_ConsumptionDatas);
						}
						CurrentDistrict currentDistrict = ((nativeArray2.Length > 0) ? nativeArray2[i] : default(CurrentDistrict));
                        CurrentOverlayDistrict currentOverlayDistrict = overlayDistricts.Length > 0 ? overlayDistricts[i] : default(CurrentOverlayDistrict);
                        GarbageAccumulationSystem.GetGarbageAccumulation(entity, prefab, ref consumptionData, currentDistrict, currentOverlayDistrict, dynamicBuffer, this.m_Citizens, this.m_SpawnableDatas, this.m_ZoneDatas, this.m_HomelessHousehold, this.m_HouseholdCitizens, this.m_Renters, this.m_Employees, this.m_Students, this.m_Occupants, this.m_Patients, this.m_DistrictModifiers, ref this.m_GarbageParameters, in this.m_OverlayDistrictContext);
                        float num3 = consumptionData.m_GarbageAccumulation / 128f;
						if (num3 > 0f)
						{
							float num4 = num3 * fee;
							num += num3;
							num2 += num4;
							BuildingPropertyData buildingPropertyData;
							bool flag = this.m_BuildingPropertyDatas.TryGetComponent(prefab, out buildingPropertyData) && PropertyUtils.IsMixedBuilding(buildingPropertyData);
							float num5 = 0f;
							float num6 = 0f;
							int num7 = 0;
							if (flag)
							{
								num5 = num4 * this.m_EconomyParameters.m_MixedBuildingCompanyRentPercentage;
								num6 = num4 - num5;
								for (int j = 0; j < dynamicBuffer2.Length; j++)
								{
									if (this.m_HouseholdCitizens.HasBuffer(dynamicBuffer2[j].m_Renter))
									{
										num7++;
									}
								}
							}
							for (int k = 0; k < dynamicBuffer2.Length; k++)
							{
								Entity renter = dynamicBuffer2[k].m_Renter;
								DynamicBuffer<Resources> dynamicBuffer3;
								if (!this.m_Storages.HasComponent(renter) && this.m_Resources.TryGetBuffer(renter, out dynamicBuffer3))
								{
									float num8;
									if (flag)
									{
										if (this.m_HouseholdCitizens.HasBuffer(renter))
										{
											num8 = ((num7 > 0) ? (num6 / (float)num7) : 0f);
										}
										else
										{
											num8 = num5;
										}
									}
									else
									{
										num8 = num4 / (float)dynamicBuffer2.Length;
									}
                                    int num9 = MathUtils.RoundToIntRandom(ref random, num8);
                                    m_SmallCityFinance.Get().AddMoney(renter, num9, FinanceType.Garbage, dynamicBuffer3);
                                }
							}
						}
					}
				}
				if (num > 0f)
				{
					this.m_FeeQueue.Enqueue(new ServiceFeeSystem.FeeEvent
					{
						m_Resource = PlayerResource.Garbage,
						m_Amount = num,
						m_Cost = num2,
						m_Outside = false
					});
				}
			}

			// Token: 0x060074D6 RID: 29910 RVA: 0x0041EE8E File Offset: 0x0041D08E
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400B760 RID: 46944
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400B761 RID: 46945
			[ReadOnly]
			public BufferTypeHandle<Renter> m_RenterType;

			// Token: 0x0400B762 RID: 46946
			[ReadOnly]
			public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

			// Token: 0x0400B763 RID: 46947
			[ReadOnly]
			public ComponentTypeHandle<CurrentDistrict> m_CurrentDistrictType;
            [ReadOnly]
            public ComponentTypeHandle<CurrentOverlayDistrict> m_CurrentOverlayDistrictType;

            // Token: 0x0400B764 RID: 46948
            [ReadOnly]
			public BufferTypeHandle<InstalledUpgrade> m_InstalledUpgradeType;

			// Token: 0x0400B765 RID: 46949
			[ReadOnly]
			public ComponentLookup<Citizen> m_Citizens;

			// Token: 0x0400B766 RID: 46950
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_Prefabs;

			// Token: 0x0400B767 RID: 46951
			[ReadOnly]
			public ComponentLookup<ConsumptionData> m_ConsumptionDatas;

			// Token: 0x0400B768 RID: 46952
			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> m_SpawnableDatas;

			// Token: 0x0400B769 RID: 46953
			[ReadOnly]
			public ComponentLookup<ZoneData> m_ZoneDatas;

			// Token: 0x0400B76A RID: 46954
			[ReadOnly]
			public ComponentLookup<HomelessHousehold> m_HomelessHousehold;

			// Token: 0x0400B76B RID: 46955
			[ReadOnly]
			public ComponentLookup<Game.Companies.StorageCompany> m_Storages;

			// Token: 0x0400B76C RID: 46956
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> m_BuildingPropertyDatas;

			// Token: 0x0400B76D RID: 46957
			[ReadOnly]
			public BufferLookup<HouseholdCitizen> m_HouseholdCitizens;

			// Token: 0x0400B76E RID: 46958
			[ReadOnly]
			public BufferLookup<Employee> m_Employees;

			// Token: 0x0400B76F RID: 46959
			[ReadOnly]
			public BufferLookup<Renter> m_Renters;

			// Token: 0x0400B770 RID: 46960
			[ReadOnly]
			public BufferLookup<Game.Buildings.Student> m_Students;

			// Token: 0x0400B771 RID: 46961
			[ReadOnly]
			public BufferLookup<Occupant> m_Occupants;

			// Token: 0x0400B772 RID: 46962
			[ReadOnly]
			public BufferLookup<Patient> m_Patients;

			// Token: 0x0400B773 RID: 46963
			[NativeDisableParallelForRestriction]
			public BufferLookup<Resources> m_Resources;

			// Token: 0x0400B774 RID: 46964
			[ReadOnly]
			public BufferLookup<DistrictModifier> m_DistrictModifiers;

			// Token: 0x0400B775 RID: 46965
			[ReadOnly]
			public BufferLookup<CityModifier> m_CityModifiers;

			// Token: 0x0400B776 RID: 46966
			[ReadOnly]
			public BufferLookup<ServiceFee> m_Fees;

			// Token: 0x0400B777 RID: 46967
			[ReadOnly]
			public Entity m_City;

			// Token: 0x0400B778 RID: 46968
			[ReadOnly]
			public uint m_UpdateFrameIndex;

			// Token: 0x0400B779 RID: 46969
			[ReadOnly]
			public RandomSeed m_RandomSeed;

			// Token: 0x0400B77A RID: 46970
			[ReadOnly]
			public GarbageParameterData m_GarbageParameters;

			// Token: 0x0400B77B RID: 46971
			[ReadOnly]
			public EconomyParameterData m_EconomyParameters;

			// Token: 0x0400B77C RID: 46972
			public NativeQueue<ServiceFeeSystem.FeeEvent>.ParallelWriter m_FeeQueue;
		}

		// Token: 0x02001806 RID: 6150
		private struct TypeHandle
		{
			// Token: 0x060074D7 RID: 29911 RVA: 0x0041EE9C File Offset: 0x0041D09C
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Game_Buildings_Renter_RO_BufferTypeHandle = state.GetBufferTypeHandle<Renter>(true);
				this.__Game_Buildings_ElectricityConsumer_RO_ComponentTypeHandle = state.GetComponentTypeHandle<ElectricityConsumer>(true);
				this.__Game_Buildings_WaterConsumer_RO_ComponentTypeHandle = state.GetComponentTypeHandle<WaterConsumer>(true);
				this.__Game_Economy_Resources_RW_BufferLookup = state.GetBufferLookup<Resources>(false);
				this.__Game_City_ServiceFee_RO_BufferLookup = state.GetBufferLookup<ServiceFee>(true);
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Areas_CurrentDistrict_RO_ComponentTypeHandle = state.GetComponentTypeHandle<CurrentDistrict>(true);
				this.__Game_Buildings_InstalledUpgrade_RO_BufferTypeHandle = state.GetBufferTypeHandle<InstalledUpgrade>(true);
				this.__Game_Citizens_Citizen_RO_ComponentLookup = state.GetComponentLookup<Citizen>(true);
				this.__Game_Prefabs_PrefabRef_RO_ComponentLookup = state.GetComponentLookup<PrefabRef>(true);
				this.__Game_Prefabs_ConsumptionData_RO_ComponentLookup = state.GetComponentLookup<ConsumptionData>(true);
				this.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup = state.GetComponentLookup<SpawnableBuildingData>(true);
				this.__Game_Prefabs_ZoneData_RO_ComponentLookup = state.GetComponentLookup<ZoneData>(true);
				this.__Game_Citizens_HomelessHousehold_RO_ComponentLookup = state.GetComponentLookup<HomelessHousehold>(true);
				this.__Game_Companies_StorageCompany_RO_ComponentLookup = state.GetComponentLookup<Game.Companies.StorageCompany>(true);
				this.__Game_Prefabs_BuildingPropertyData_RO_ComponentLookup = state.GetComponentLookup<BuildingPropertyData>(true);
				this.__Game_Citizens_HouseholdCitizen_RO_BufferLookup = state.GetBufferLookup<HouseholdCitizen>(true);
				this.__Game_Companies_Employee_RO_BufferLookup = state.GetBufferLookup<Employee>(true);
				this.__Game_Buildings_Renter_RO_BufferLookup = state.GetBufferLookup<Renter>(true);
				this.__Game_Buildings_Student_RO_BufferLookup = state.GetBufferLookup<Game.Buildings.Student>(true);
				this.__Game_Buildings_Occupant_RO_BufferLookup = state.GetBufferLookup<Occupant>(true);
				this.__Game_Buildings_Patient_RO_BufferLookup = state.GetBufferLookup<Patient>(true);
				this.__Game_Areas_DistrictModifier_RO_BufferLookup = state.GetBufferLookup<DistrictModifier>(true);
				this.__Game_City_CityModifier_RO_BufferLookup = state.GetBufferLookup<CityModifier>(true);
			}

			// Token: 0x0400B77D RID: 46973
			[ReadOnly]
			public BufferTypeHandle<Renter> __Game_Buildings_Renter_RO_BufferTypeHandle;

			// Token: 0x0400B77E RID: 46974
			[ReadOnly]
			public ComponentTypeHandle<ElectricityConsumer> __Game_Buildings_ElectricityConsumer_RO_ComponentTypeHandle;

			// Token: 0x0400B77F RID: 46975
			[ReadOnly]
			public ComponentTypeHandle<WaterConsumer> __Game_Buildings_WaterConsumer_RO_ComponentTypeHandle;

			// Token: 0x0400B780 RID: 46976
			public BufferLookup<Resources> __Game_Economy_Resources_RW_BufferLookup;

			// Token: 0x0400B781 RID: 46977
			[ReadOnly]
			public BufferLookup<ServiceFee> __Game_City_ServiceFee_RO_BufferLookup;

			// Token: 0x0400B782 RID: 46978
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			// Token: 0x0400B783 RID: 46979
			[ReadOnly]
			public ComponentTypeHandle<CurrentDistrict> __Game_Areas_CurrentDistrict_RO_ComponentTypeHandle;

			// Token: 0x0400B784 RID: 46980
			[ReadOnly]
			public BufferTypeHandle<InstalledUpgrade> __Game_Buildings_InstalledUpgrade_RO_BufferTypeHandle;

			// Token: 0x0400B785 RID: 46981
			[ReadOnly]
			public ComponentLookup<Citizen> __Game_Citizens_Citizen_RO_ComponentLookup;

			// Token: 0x0400B786 RID: 46982
			[ReadOnly]
			public ComponentLookup<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentLookup;

			// Token: 0x0400B787 RID: 46983
			[ReadOnly]
			public ComponentLookup<ConsumptionData> __Game_Prefabs_ConsumptionData_RO_ComponentLookup;

			// Token: 0x0400B788 RID: 46984
			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> __Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup;

			// Token: 0x0400B789 RID: 46985
			[ReadOnly]
			public ComponentLookup<ZoneData> __Game_Prefabs_ZoneData_RO_ComponentLookup;

			// Token: 0x0400B78A RID: 46986
			[ReadOnly]
			public ComponentLookup<HomelessHousehold> __Game_Citizens_HomelessHousehold_RO_ComponentLookup;

			// Token: 0x0400B78B RID: 46987
			[ReadOnly]
			public ComponentLookup<Game.Companies.StorageCompany> __Game_Companies_StorageCompany_RO_ComponentLookup;

			// Token: 0x0400B78C RID: 46988
			[ReadOnly]
			public ComponentLookup<BuildingPropertyData> __Game_Prefabs_BuildingPropertyData_RO_ComponentLookup;

			// Token: 0x0400B78D RID: 46989
			[ReadOnly]
			public BufferLookup<HouseholdCitizen> __Game_Citizens_HouseholdCitizen_RO_BufferLookup;

			// Token: 0x0400B78E RID: 46990
			[ReadOnly]
			public BufferLookup<Employee> __Game_Companies_Employee_RO_BufferLookup;

			// Token: 0x0400B78F RID: 46991
			[ReadOnly]
			public BufferLookup<Renter> __Game_Buildings_Renter_RO_BufferLookup;

			// Token: 0x0400B790 RID: 46992
			[ReadOnly]
			public BufferLookup<Game.Buildings.Student> __Game_Buildings_Student_RO_BufferLookup;

			// Token: 0x0400B791 RID: 46993
			[ReadOnly]
			public BufferLookup<Occupant> __Game_Buildings_Occupant_RO_BufferLookup;

			// Token: 0x0400B792 RID: 46994
			[ReadOnly]
			public BufferLookup<Patient> __Game_Buildings_Patient_RO_BufferLookup;

			// Token: 0x0400B793 RID: 46995
			[ReadOnly]
			public BufferLookup<DistrictModifier> __Game_Areas_DistrictModifier_RO_BufferLookup;

			// Token: 0x0400B794 RID: 46996
			[ReadOnly]
			public BufferLookup<CityModifier> __Game_City_CityModifier_RO_BufferLookup;
		}
	}
}

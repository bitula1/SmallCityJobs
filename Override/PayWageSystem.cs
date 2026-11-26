using System.Runtime.CompilerServices;
using Game.Agents;
using Game.Citizens;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Prefabs;
using Game.Tools;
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
using BitulaMod.Config;

namespace BitulaMod.Override
{
	// Token: 0x020017E2 RID: 6114
	public partial class PayWageSystem : GameSystemBase
	{
		// Token: 0x06007404 RID: 29700 RVA: 0x0041850B File Offset: 0x0041670B
		public override int GetUpdateInterval(SystemUpdatePhase phase)
		{
			return 262144 / (PayWageSystem.kUpdatesPerDay * 16);
		}

		// Token: 0x06007405 RID: 29701 RVA: 0x0041851C File Offset: 0x0041671C
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_TaxSystem = base.World.GetOrCreateSystemManaged<TaxSystem>();
			this.m_PaymentQueue = new NativeQueue<PayWageSystem.Payment>(Allocator.Persistent);
			this.m_EconomyParameterGroup = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<EconomyParameterData>() });
			this.m_HouseholdGroup = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadOnly<Household>(),
				ComponentType.ReadOnly<UpdateFrame>(),
				ComponentType.ReadOnly<HouseholdCitizen>(),
				ComponentType.Exclude<TouristHousehold>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>()
			});
			base.RequireForUpdate(this.m_EconomyParameterGroup);
			base.RequireForUpdate(this.m_HouseholdGroup);
		}

		// Token: 0x06007406 RID: 29702 RVA: 0x004185F2 File Offset: 0x004167F2
		[Preserve]
		protected override void OnDestroy()
		{
			this.m_PaymentQueue.Dispose();
			base.OnDestroy();
		}

		// Token: 0x06007407 RID: 29703 RVA: 0x00418608 File Offset: 0x00416808
		[Preserve]
		protected override void OnUpdate()
		{
			uint updateFrame = SimulationUtils.GetUpdateFrame(this.m_SimulationSystem.frameIndex, PayWageSystem.kUpdatesPerDay, 16);
			PayWageSystem.PayWageJob payWageJob = default(PayWageSystem.PayWageJob);
			payWageJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			payWageJob.m_HouseholdCitizenType = InternalCompilerInterface.GetBufferTypeHandle<HouseholdCitizen>(ref this.__TypeHandle.__Game_Citizens_HouseholdCitizen_RO_BufferTypeHandle, ref base.CheckedStateRef);
			payWageJob.m_ResourcesType = InternalCompilerInterface.GetBufferTypeHandle<Game.Economy.Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferTypeHandle, ref base.CheckedStateRef);
			payWageJob.m_TaxPayerType = InternalCompilerInterface.GetComponentTypeHandle<TaxPayer>(ref this.__TypeHandle.__Game_Agents_TaxPayer_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			payWageJob.m_CommuterHouseholdType = InternalCompilerInterface.GetComponentTypeHandle<CommuterHousehold>(ref this.__TypeHandle.__Game_Citizens_CommuterHousehold_RO_ComponentTypeHandle, ref base.CheckedStateRef);
			payWageJob.m_UpdateFrameType = base.GetSharedComponentTypeHandle<UpdateFrame>();
			payWageJob.m_Workers = InternalCompilerInterface.GetComponentLookup<Worker>(ref this.__TypeHandle.__Game_Citizens_Worker_RO_ComponentLookup, ref base.CheckedStateRef);
			payWageJob.m_Citizens = InternalCompilerInterface.GetComponentLookup<Citizen>(ref this.__TypeHandle.__Game_Citizens_Citizen_RW_ComponentLookup, ref base.CheckedStateRef);
			payWageJob.m_Companies = InternalCompilerInterface.GetComponentLookup<CompanyData>(ref this.__TypeHandle.__Game_Companies_CompanyData_RO_ComponentLookup, ref base.CheckedStateRef);
			payWageJob.m_EmployeeBufs = InternalCompilerInterface.GetBufferLookup<Employee>(ref this.__TypeHandle.__Game_Companies_Employee_RO_BufferLookup, ref base.CheckedStateRef);
			payWageJob.m_OutsideConnections = InternalCompilerInterface.GetComponentLookup<Game.Objects.OutsideConnection>(ref this.__TypeHandle.__Game_Objects_OutsideConnection_RO_ComponentLookup, ref base.CheckedStateRef);
			payWageJob.m_EconomyParameters = this.m_EconomyParameterGroup.GetSingleton<EconomyParameterData>();
			payWageJob.m_UpdateFrameIndex = updateFrame;
			payWageJob.m_PaymentQueue = this.m_PaymentQueue.AsParallelWriter();
			payWageJob.m_TaxRates = this.m_TaxSystem.GetTaxRates();
			JobHandle jobHandle = payWageJob.ScheduleParallel(this.m_HouseholdGroup, base.Dependency);
			this.m_TaxSystem.AddReader(jobHandle);
			PayWageSystem.PayJob payJob = default(PayWageSystem.PayJob);
			payJob.m_Resources = InternalCompilerInterface.GetBufferLookup<Game.Economy.Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferLookup, ref base.CheckedStateRef);
			payJob.m_PaymentQueue = this.m_PaymentQueue;
            payJob.m_SmallCityFinance = SmallCity<SCCompanyFinance>.Create(ref base.CheckedStateRef);
            PayWageSystem.PayJob payJob2 = payJob;
			base.Dependency = payJob2.Schedule(jobHandle);
		}

		// Token: 0x06007408 RID: 29704 RVA: 0x00418804 File Offset: 0x00416A04
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			entityQueryBuilder.Dispose();
		}

		// Token: 0x06007409 RID: 29705 RVA: 0x00418825 File Offset: 0x00416A25
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x0600740A RID: 29706 RVA: 0x00006FBB File Offset: 0x000051BB
		[Preserve]
		public PayWageSystem()
		{
		}

		// Token: 0x0400B604 RID: 46596
		public static readonly int kUpdatesPerDay = 32;

		// Token: 0x0400B605 RID: 46597
		private SimulationSystem m_SimulationSystem;

		// Token: 0x0400B606 RID: 46598
		private TaxSystem m_TaxSystem;

		// Token: 0x0400B607 RID: 46599
		private EntityQuery m_EconomyParameterGroup;

		// Token: 0x0400B608 RID: 46600
		private EntityQuery m_HouseholdGroup;

		// Token: 0x0400B609 RID: 46601
		private NativeQueue<PayWageSystem.Payment> m_PaymentQueue;

		// Token: 0x0400B60A RID: 46602
		private PayWageSystem.TypeHandle __TypeHandle;

		// Token: 0x020017E3 RID: 6115
		private struct Payment
		{
			// Token: 0x0400B60B RID: 46603
			public Entity m_Target;

			// Token: 0x0400B60C RID: 46604
			public int m_Amount;
		}

		// Token: 0x020017E4 RID: 6116
		[BurstCompile]
		private struct PayJob : IJob
		{
            // Token: 0x0600740C RID: 29708 RVA: 0x00418854 File Offset: 0x00416A54
            public SmallCity<SCCompanyFinance> m_SmallCityFinance;
            public void Execute()
			{
				PayWageSystem.Payment payment;
				while (this.m_PaymentQueue.TryDequeue(out payment))
				{
					if (this.m_Resources.HasBuffer(payment.m_Target))
					{
                        if (this.m_Resources.HasBuffer(payment.m_Target)) {
                            m_SmallCityFinance.Get().AddMoney(payment.m_Target, -payment.m_Amount, FinanceType.Wages, this.m_Resources[payment.m_Target]);
                        }
                    }
				}
			}

			// Token: 0x0400B60D RID: 46605
			public NativeQueue<PayWageSystem.Payment> m_PaymentQueue;

			// Token: 0x0400B60E RID: 46606
			public BufferLookup<Game.Economy.Resources> m_Resources;
		}

		// Token: 0x020017E5 RID: 6117
		[BurstCompile]
		private struct PayWageJob : IJobChunk
		{
			// Token: 0x0600740D RID: 29709 RVA: 0x004188A4 File Offset: 0x00416AA4
			private void PayWage(Entity workplace, Entity worker, Entity household, Worker workerData, ref TaxPayer taxPayer, DynamicBuffer<Game.Economy.Resources> resources, CitizenAge age, bool isCommuter, ref EconomyParameterData economyParameters)
			{
				int num = 0;
				Citizen citizen = this.m_Citizens[worker];
				if (workplace != Entity.Null && this.m_EmployeeBufs.HasBuffer(workplace))
				{
					bool flag = false;
					for (int i = 0; i < this.m_EmployeeBufs[workplace].Length; i++)
					{
						if (this.m_EmployeeBufs[workplace][i].m_Worker == worker)
						{
							flag = true;
							break;
						}
					}
					if (!flag)
					{
						return;
					}
					int num2 = economyParameters.GetWage((int)workerData.m_Level, false);
					if (isCommuter)
					{
						num2 = Mathf.RoundToInt((float)num2 * economyParameters.m_CommuterWageMultiplier);
					}
					num = num2 / PayWageSystem.kUpdatesPerDay;
					if (this.m_Companies.HasComponent(workplace))
					{
						this.m_PaymentQueue.Enqueue(new PayWageSystem.Payment
						{
							m_Target = workplace,
							m_Amount = -num
						});
					}
					if (citizen.m_UnemploymentCounter > 0)
					{
						citizen.m_UnemploymentCounter = 0;
						this.m_Citizens[worker] = citizen;
					}
				}
				else if (age == CitizenAge.Child)
				{
					num = economyParameters.m_FamilyAllowance / PayWageSystem.kUpdatesPerDay;
				}
				else if (age == CitizenAge.Elderly)
				{
					num = economyParameters.m_Pension / PayWageSystem.kUpdatesPerDay;
				}
				else if ((float)citizen.m_UnemploymentCounter < economyParameters.m_UnemploymentAllowanceMaxDays * (float)PayWageSystem.kUpdatesPerDay)
				{
					citizen.m_UnemploymentCounter++;
					this.m_Citizens[worker] = citizen;
					num = economyParameters.m_UnemploymentBenefit / PayWageSystem.kUpdatesPerDay;
				}
				EconomyUtils.AddResources(Resource.Money, num, resources);
				int residentialTaxRate = TaxSystem.GetResidentialTaxRate((int)workerData.m_Level, this.m_TaxRates);
				bool flag2 = this.m_OutsideConnections.HasComponent(workplace);
				num -= economyParameters.m_ResidentialMinimumEarnings / PayWageSystem.kUpdatesPerDay;
				if (!isCommuter && !flag2 && num > 0)
				{
					taxPayer.m_AverageTaxRate = Mathf.RoundToInt(math.lerp((float)taxPayer.m_AverageTaxRate, (float)residentialTaxRate, (float)num / (float)(num + taxPayer.m_UntaxedIncome)));
					taxPayer.m_UntaxedIncome += num;
				}
			}

			// Token: 0x0600740E RID: 29710 RVA: 0x00418A9C File Offset: 0x00416C9C
			public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				if (this.m_UpdateFrameIndex != chunk.GetSharedComponent<UpdateFrame>(this.m_UpdateFrameType).m_Index)
				{
					return;
				}
				bool flag = chunk.Has<CommuterHousehold>(ref this.m_CommuterHouseholdType);
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				NativeArray<TaxPayer> nativeArray2 = chunk.GetNativeArray<TaxPayer>(ref this.m_TaxPayerType);
				BufferAccessor<HouseholdCitizen> bufferAccessor = chunk.GetBufferAccessor<HouseholdCitizen>(ref this.m_HouseholdCitizenType);
				BufferAccessor<Game.Economy.Resources> bufferAccessor2 = chunk.GetBufferAccessor<Game.Economy.Resources>(ref this.m_ResourcesType);
				for (int i = 0; i < chunk.Count; i++)
				{
					Entity entity = nativeArray[i];
					DynamicBuffer<HouseholdCitizen> dynamicBuffer = bufferAccessor[i];
					DynamicBuffer<Game.Economy.Resources> dynamicBuffer2 = bufferAccessor2[i];
					TaxPayer taxPayer = nativeArray2[i];
					for (int j = 0; j < dynamicBuffer.Length; j++)
					{
						Entity citizen = dynamicBuffer[j].m_Citizen;
						Entity entity2 = Entity.Null;
						Worker worker = default(Worker);
						if (this.m_Workers.HasComponent(citizen))
						{
							entity2 = this.m_Workers[citizen].m_Workplace;
							worker = this.m_Workers[citizen];
						}
						CitizenAge age = this.m_Citizens[citizen].GetAge();
						this.PayWage(entity2, citizen, entity, worker, ref taxPayer, dynamicBuffer2, age, flag, ref this.m_EconomyParameters);
					}
					nativeArray2[i] = taxPayer;
				}
			}

			// Token: 0x0600740F RID: 29711 RVA: 0x00418BF7 File Offset: 0x00416DF7
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400B60F RID: 46607
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400B610 RID: 46608
			public ComponentTypeHandle<TaxPayer> m_TaxPayerType;

			// Token: 0x0400B611 RID: 46609
			[ReadOnly]
			public BufferTypeHandle<HouseholdCitizen> m_HouseholdCitizenType;

			// Token: 0x0400B612 RID: 46610
			public BufferTypeHandle<Game.Economy.Resources> m_ResourcesType;

			// Token: 0x0400B613 RID: 46611
			[ReadOnly]
			public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

			// Token: 0x0400B614 RID: 46612
			[ReadOnly]
			public ComponentTypeHandle<CommuterHousehold> m_CommuterHouseholdType;

			// Token: 0x0400B615 RID: 46613
			[ReadOnly]
			public ComponentLookup<CompanyData> m_Companies;

			// Token: 0x0400B616 RID: 46614
			[ReadOnly]
			public BufferLookup<Employee> m_EmployeeBufs;

			// Token: 0x0400B617 RID: 46615
			[ReadOnly]
			public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

			// Token: 0x0400B618 RID: 46616
			[NativeDisableParallelForRestriction]
			public ComponentLookup<Citizen> m_Citizens;

			// Token: 0x0400B619 RID: 46617
			[ReadOnly]
			public ComponentLookup<Worker> m_Workers;

			// Token: 0x0400B61A RID: 46618
			[ReadOnly]
			public NativeArray<int> m_TaxRates;

			// Token: 0x0400B61B RID: 46619
			public EconomyParameterData m_EconomyParameters;

			// Token: 0x0400B61C RID: 46620
			public uint m_UpdateFrameIndex;

			// Token: 0x0400B61D RID: 46621
			public NativeQueue<PayWageSystem.Payment>.ParallelWriter m_PaymentQueue;
		}

		// Token: 0x020017E6 RID: 6118
		private struct TypeHandle
		{
			// Token: 0x06007410 RID: 29712 RVA: 0x00418C04 File Offset: 0x00416E04
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Citizens_HouseholdCitizen_RO_BufferTypeHandle = state.GetBufferTypeHandle<HouseholdCitizen>(true);
				this.__Game_Economy_Resources_RW_BufferTypeHandle = state.GetBufferTypeHandle<Game.Economy.Resources>(false);
				this.__Game_Agents_TaxPayer_RW_ComponentTypeHandle = state.GetComponentTypeHandle<TaxPayer>(false);
				this.__Game_Citizens_CommuterHousehold_RO_ComponentTypeHandle = state.GetComponentTypeHandle<CommuterHousehold>(true);
				this.__Game_Citizens_Worker_RO_ComponentLookup = state.GetComponentLookup<Worker>(true);
				this.__Game_Citizens_Citizen_RW_ComponentLookup = state.GetComponentLookup<Citizen>(false);
				this.__Game_Companies_CompanyData_RO_ComponentLookup = state.GetComponentLookup<CompanyData>(true);
				this.__Game_Companies_Employee_RO_BufferLookup = state.GetBufferLookup<Employee>(true);
				this.__Game_Objects_OutsideConnection_RO_ComponentLookup = state.GetComponentLookup<Game.Objects.OutsideConnection>(true);
				this.__Game_Economy_Resources_RW_BufferLookup = state.GetBufferLookup<Game.Economy.Resources>(false);
			}

			// Token: 0x0400B61E RID: 46622
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			// Token: 0x0400B61F RID: 46623
			[ReadOnly]
			public BufferTypeHandle<HouseholdCitizen> __Game_Citizens_HouseholdCitizen_RO_BufferTypeHandle;

			// Token: 0x0400B620 RID: 46624
			public BufferTypeHandle<Game.Economy.Resources> __Game_Economy_Resources_RW_BufferTypeHandle;

			// Token: 0x0400B621 RID: 46625
			public ComponentTypeHandle<TaxPayer> __Game_Agents_TaxPayer_RW_ComponentTypeHandle;

			// Token: 0x0400B622 RID: 46626
			[ReadOnly]
			public ComponentTypeHandle<CommuterHousehold> __Game_Citizens_CommuterHousehold_RO_ComponentTypeHandle;

			// Token: 0x0400B623 RID: 46627
			[ReadOnly]
			public ComponentLookup<Worker> __Game_Citizens_Worker_RO_ComponentLookup;

			// Token: 0x0400B624 RID: 46628
			public ComponentLookup<Citizen> __Game_Citizens_Citizen_RW_ComponentLookup;

			// Token: 0x0400B625 RID: 46629
			[ReadOnly]
			public ComponentLookup<CompanyData> __Game_Companies_CompanyData_RO_ComponentLookup;

			// Token: 0x0400B626 RID: 46630
			[ReadOnly]
			public BufferLookup<Employee> __Game_Companies_Employee_RO_BufferLookup;

			// Token: 0x0400B627 RID: 46631
			[ReadOnly]
			public ComponentLookup<Game.Objects.OutsideConnection> __Game_Objects_OutsideConnection_RO_ComponentLookup;

			// Token: 0x0400B628 RID: 46632
			public BufferLookup<Game.Economy.Resources> __Game_Economy_Resources_RW_BufferLookup;
		}
	}
}

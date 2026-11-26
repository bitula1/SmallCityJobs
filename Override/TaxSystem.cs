using System;
using System.Runtime.CompilerServices;
using Colossal.Entities;
using Colossal.Serialization.Entities;
using Game.Agents;
using Game.Areas;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Prefabs;
using Game.Prefabs.Modes;
using Game.Serialization;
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

namespace BitulaMod.Override
{
	// Token: 0x020017FC RID: 6140
	public partial class TaxSystem : GameSystemBase, ITaxSystem, IDefaultSerializable, ISerializable, IPostDeserialize
	{
		// Token: 0x06007477 RID: 29815 RVA: 0x0041BD26 File Offset: 0x00419F26
		public override int GetUpdateInterval(SystemUpdatePhase phase)
		{
			return 262144 / (TaxSystem.kUpdatesPerDay * 16);
		}

		// Token: 0x17000E0A RID: 3594
		// (get) Token: 0x06007478 RID: 29816 RVA: 0x0041BD36 File Offset: 0x00419F36
		// (set) Token: 0x06007479 RID: 29817 RVA: 0x0041BD44 File Offset: 0x00419F44
		public int TaxRate
		{
			get
			{
				return this.m_TaxRates[0];
			}
			set
			{
				this.m_TaxRates[0] = math.min(this.m_TaxParameterData.m_TotalTaxLimits.y, math.max(this.m_TaxParameterData.m_TotalTaxLimits.x, value));
				this.EnsureAreaTaxRateLimits(TaxAreaType.Residential);
				this.EnsureAreaTaxRateLimits(TaxAreaType.Commercial);
				this.EnsureAreaTaxRateLimits(TaxAreaType.Industrial);
				this.EnsureAreaTaxRateLimits(TaxAreaType.Office);
			}
		}

		// Token: 0x0600747A RID: 29818 RVA: 0x0041BDA4 File Offset: 0x00419FA4
		protected override void OnGameLoaded(Context serializationContext)
		{
			base.OnGameLoaded(serializationContext);
			if (this.m_GameModeSettingQuery.IsEmptyIgnoreFilter)
			{
				this.m_TaxPaidMultiplier = new float3(1f, 1f, 1f);
				return;
			}
			ModeSettingData singleton = this.m_GameModeSettingQuery.GetSingleton<ModeSettingData>();
			if (singleton.m_Enable)
			{
				this.m_TaxPaidMultiplier = singleton.m_TaxPaidMultiplier;
				return;
			}
			this.m_TaxPaidMultiplier = new float3(1f, 1f, 1f);
		}

		// Token: 0x0600747B RID: 29819 RVA: 0x0041BE1C File Offset: 0x0041A01C
		public TaxParameterData GetTaxParameterData()
		{
			if (!this.m_TaxParameterGroup.IsEmptyIgnoreFilter)
			{
				this.EnsureTaxParameterData();
				return this.m_TaxParameterData;
			}
			return default(TaxParameterData);
		}

		// Token: 0x0600747C RID: 29820 RVA: 0x0041BE4C File Offset: 0x0041A04C
		public static int GetTax(TaxPayer payer)
		{
			return (int)math.round(0.01f * (float)payer.m_AverageTaxRate * (float)payer.m_UntaxedIncome);
		}

		// Token: 0x0600747D RID: 29821 RVA: 0x0041BE69 File Offset: 0x0041A069
		public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
		{
			writer.Write(this.m_TaxRates.Length);
			writer.Write(this.m_TaxRates);
		}

		// Token: 0x0600747E RID: 29822 RVA: 0x0041BE98 File Offset: 0x0041A098
		public void Deserialize<TReader>(TReader reader) where TReader : IReader
		{
			if (reader.context.version >= Game.Version.averageTaxRate)
			{
				int num;
				if (reader.context.version >= Game.Version.taxRateArrayLength)
				{
					reader.Read(out num);
				}
				else
				{
					num = 53;
				}
				NativeArray<int> nativeArray = new NativeArray<int>(num, Allocator.Temp, NativeArrayOptions.ClearMemory);
				reader.Read(nativeArray);
				for (int i = 0; i < nativeArray.Length; i++)
				{
					this.m_TaxRates[i] = nativeArray[i];
				}
				nativeArray.Dispose();
			}
			if (!reader.context.format.Has<FormatTags>(FormatTags.FishResource))
			{
				for (int j = 90; j > 50; j--)
				{
					this.m_TaxRates[j] = this.m_TaxRates[j - 1];
				}
				this.m_TaxRates[10 + EconomyUtils.GetResourceIndex(Resource.Fish)] = 0;
				this.m_TaxRates[51 + EconomyUtils.GetResourceIndex(Resource.Fish)] = 0;
			}
		}

		// Token: 0x0600747F RID: 29823 RVA: 0x0041BFCC File Offset: 0x0041A1CC
		public void SetDefaults(Context context)
		{
			this.m_TaxRates[0] = 10;
			for (int i = 1; i < this.m_TaxRates.Length; i++)
			{
				this.m_TaxRates[i] = 0;
			}
		}

		// Token: 0x06007480 RID: 29824 RVA: 0x0041C00A File Offset: 0x0041A20A
		[Preserve]
		protected override void OnDestroy()
		{
			this.m_TaxRates.Dispose();
			base.OnDestroy();
		}

		// Token: 0x06007481 RID: 29825 RVA: 0x0041C020 File Offset: 0x0041A220
		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_CityStatisticsSystem = base.World.GetOrCreateSystemManaged<CityStatisticsSystem>();
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_ResourceSystem = base.World.GetOrCreateSystemManaged<ResourceSystem>();
			this.m_ResidentialTaxPayerGroup = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadWrite<TaxPayer>(),
				ComponentType.ReadOnly<UpdateFrame>(),
				ComponentType.ReadWrite<Resources>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>(),
				ComponentType.ReadOnly<Household>()
			});
			this.m_CommercialTaxPayerGroup = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadWrite<TaxPayer>(),
				ComponentType.ReadOnly<UpdateFrame>(),
				ComponentType.ReadWrite<Resources>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>(),
				ComponentType.ReadOnly<ServiceAvailable>()
			});
			this.m_IndustrialTaxPayerGroup = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadWrite<TaxPayer>(),
				ComponentType.ReadOnly<UpdateFrame>(),
				ComponentType.ReadWrite<Resources>(),
				ComponentType.ReadOnly<Game.Companies.ProcessingCompany>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>(),
				ComponentType.Exclude<Game.Companies.StorageCompany>(),
				ComponentType.Exclude<ServiceAvailable>()
			});
			this.m_TaxParameterGroup = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<TaxParameterData>() });
			this.m_GameModeSettingQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<ModeSettingData>() });
			this.m_TaxRates = new NativeArray<int>(92, Allocator.Persistent, NativeArrayOptions.ClearMemory);
			this.m_TaxRates[0] = 10;
			this.m_TaxPaidMultiplier = new float3(1f, 1f, 1f);
			base.RequireForUpdate(this.m_TaxParameterGroup);
		}

		// Token: 0x06007482 RID: 29826 RVA: 0x0041C20C File Offset: 0x0041A40C
		public void PostDeserialize(Context context)
		{
			if (context.version < Game.Version.averageTaxRate)
			{
				this.m_TaxRates[0] = 10;
				for (int i = 1; i < this.m_TaxRates.Length; i++)
				{
					this.m_TaxRates[i] = 0;
				}
			}
		}

		// Token: 0x06007483 RID: 29827 RVA: 0x0041C25D File Offset: 0x0041A45D
		public NativeArray<int> GetTaxRates()
		{
			return this.m_TaxRates;
		}

		// Token: 0x17000E0B RID: 3595
		// (get) Token: 0x06007484 RID: 29828 RVA: 0x0041C265 File Offset: 0x0041A465
		public JobHandle Readers
		{
			get
			{
				return this.m_Readers;
			}
		}

		// Token: 0x06007485 RID: 29829 RVA: 0x0041C26D File Offset: 0x0041A46D
		public void AddReader(JobHandle reader)
		{
			this.m_Readers = JobHandle.CombineDependencies(this.m_Readers, reader);
		}

		// Token: 0x06007486 RID: 29830 RVA: 0x0041C284 File Offset: 0x0041A484
		[Preserve]
		protected override void OnUpdate()
		{
			this.EnsureTaxParameterData();
			uint num = SimulationUtils.GetUpdateFrame(this.m_SimulationSystem.frameIndex, TaxSystem.kUpdatesPerDay, 16);
			this.m_TaxParameterData = this.m_TaxParameterGroup.GetSingleton<TaxParameterData>();
			ResourcePrefabs prefabs = this.m_ResourceSystem.GetPrefabs();
			TaxSystem.PayTaxJob payTaxJob = default(TaxSystem.PayTaxJob);
			payTaxJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			payTaxJob.m_TaxPayerType = InternalCompilerInterface.GetComponentTypeHandle<TaxPayer>(ref this.__TypeHandle.__Game_Agents_TaxPayer_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			payTaxJob.m_UpdateFrameType = base.GetSharedComponentTypeHandle<UpdateFrame>();
			payTaxJob.m_ResourceType = InternalCompilerInterface.GetBufferTypeHandle<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferTypeHandle, ref base.CheckedStateRef);
			payTaxJob.m_HouseholdCitizens = InternalCompilerInterface.GetBufferLookup<HouseholdCitizen>(ref this.__TypeHandle.__Game_Citizens_HouseholdCitizen_RO_BufferLookup, ref base.CheckedStateRef);
			payTaxJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_ProcessDatas = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_Workers = InternalCompilerInterface.GetComponentLookup<Worker>(ref this.__TypeHandle.__Game_Citizens_Worker_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_ResourcePrefabs = prefabs;
			payTaxJob.m_Type = IncomeSource.TaxResidential;
			payTaxJob.m_UpdateFrameIndex = num;
			payTaxJob.m_PaidMultiplier = this.m_TaxPaidMultiplier.x;
			JobHandle jobHandle;
			payTaxJob.m_StatisticsEventQueue = this.m_CityStatisticsSystem.GetStatisticsEventQueue(out jobHandle).AsParallelWriter();
			JobHandle jobHandle2 = payTaxJob.ScheduleParallel(this.m_ResidentialTaxPayerGroup, JobHandle.CombineDependencies(base.Dependency, jobHandle));
			this.m_CityStatisticsSystem.AddWriter(jobHandle2);
			num = SimulationUtils.GetUpdateFrame(this.m_SimulationSystem.frameIndex, TaxSystem.kUpdatesPerDay, 16);
			payTaxJob = default(TaxSystem.PayTaxJob);
			payTaxJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			payTaxJob.m_TaxPayerType = InternalCompilerInterface.GetComponentTypeHandle<TaxPayer>(ref this.__TypeHandle.__Game_Agents_TaxPayer_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			payTaxJob.m_UpdateFrameType = base.GetSharedComponentTypeHandle<UpdateFrame>();
			payTaxJob.m_ResourceType = InternalCompilerInterface.GetBufferTypeHandle<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferTypeHandle, ref base.CheckedStateRef);
			payTaxJob.m_HouseholdCitizens = InternalCompilerInterface.GetBufferLookup<HouseholdCitizen>(ref this.__TypeHandle.__Game_Citizens_HouseholdCitizen_RO_BufferLookup, ref base.CheckedStateRef);
			payTaxJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_ProcessDatas = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_Workers = InternalCompilerInterface.GetComponentLookup<Worker>(ref this.__TypeHandle.__Game_Citizens_Worker_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_ResourcePrefabs = prefabs;
			payTaxJob.m_Type = IncomeSource.TaxCommercial;
			payTaxJob.m_UpdateFrameIndex = num;
			payTaxJob.m_PaidMultiplier = this.m_TaxPaidMultiplier.y;
			payTaxJob.m_StatisticsEventQueue = this.m_CityStatisticsSystem.GetStatisticsEventQueue(out jobHandle).AsParallelWriter();
			payTaxJob.m_SmallCityFinance = SmallCity<SCCompanyFinance>.Create(ref base.CheckedStateRef);
			JobHandle jobHandle3 = payTaxJob.ScheduleParallel(this.m_CommercialTaxPayerGroup, JobHandle.CombineDependencies(base.Dependency, jobHandle));
			this.m_CityStatisticsSystem.AddWriter(jobHandle3);
			payTaxJob = default(TaxSystem.PayTaxJob);
			payTaxJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref base.CheckedStateRef);
			payTaxJob.m_TaxPayerType = InternalCompilerInterface.GetComponentTypeHandle<TaxPayer>(ref this.__TypeHandle.__Game_Agents_TaxPayer_RW_ComponentTypeHandle, ref base.CheckedStateRef);
			payTaxJob.m_UpdateFrameType = base.GetSharedComponentTypeHandle<UpdateFrame>();
			payTaxJob.m_ResourceType = InternalCompilerInterface.GetBufferTypeHandle<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RW_BufferTypeHandle, ref base.CheckedStateRef);
			payTaxJob.m_HouseholdCitizens = InternalCompilerInterface.GetBufferLookup<HouseholdCitizen>(ref this.__TypeHandle.__Game_Citizens_HouseholdCitizen_RO_BufferLookup, ref base.CheckedStateRef);
			payTaxJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_ProcessDatas = InternalCompilerInterface.GetComponentLookup<IndustrialProcessData>(ref this.__TypeHandle.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_Workers = InternalCompilerInterface.GetComponentLookup<Worker>(ref this.__TypeHandle.__Game_Citizens_Worker_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_ResourceDatas = InternalCompilerInterface.GetComponentLookup<ResourceData>(ref this.__TypeHandle.__Game_Prefabs_ResourceData_RO_ComponentLookup, ref base.CheckedStateRef);
			payTaxJob.m_ResourcePrefabs = prefabs;
			payTaxJob.m_Type = IncomeSource.TaxIndustrial;
			payTaxJob.m_UpdateFrameIndex = num;
			payTaxJob.m_PaidMultiplier = this.m_TaxPaidMultiplier.z;
			payTaxJob.m_StatisticsEventQueue = this.m_CityStatisticsSystem.GetStatisticsEventQueue(out jobHandle).AsParallelWriter();
            payTaxJob.m_SmallCityFinance = SmallCity<SCCompanyFinance>.Create(ref base.CheckedStateRef);
            JobHandle jobHandle4 = payTaxJob.ScheduleParallel(this.m_IndustrialTaxPayerGroup, JobHandle.CombineDependencies(base.Dependency, jobHandle));
			this.m_CityStatisticsSystem.AddWriter(jobHandle4);
			base.Dependency = JobHandle.CombineDependencies(jobHandle2, jobHandle3, jobHandle4);
		}

		// Token: 0x06007487 RID: 29831 RVA: 0x0041C736 File Offset: 0x0041A936
		public int GetTaxRate(TaxAreaType areaType)
		{
			return TaxSystem.GetTaxRate(areaType, this.m_TaxRates);
		}

		// Token: 0x06007488 RID: 29832 RVA: 0x0041C744 File Offset: 0x0041A944
		public static int GetTaxRate(TaxAreaType areaType, NativeArray<int> taxRates)
		{
			return taxRates[0] + taxRates[(int)areaType];
		}

		// Token: 0x06007489 RID: 29833 RVA: 0x0041C757 File Offset: 0x0041A957
		public int2 GetTaxRateRange(TaxAreaType areaType)
		{
			if (areaType == TaxAreaType.Residential)
			{
				return this.GetTaxRate(areaType) + this.GetJobLevelTaxRateRange();
			}
			return this.GetTaxRate(areaType) + this.GetResourceTaxRateRange(areaType);
		}

		// Token: 0x0600748A RID: 29834 RVA: 0x0041C783 File Offset: 0x0041A983
		public int GetModifiedTaxRate(TaxAreaType areaType, Entity district, BufferLookup<DistrictModifier> policies)
		{
			return TaxSystem.GetModifiedTaxRate(areaType, this.m_TaxRates, district, policies);
		}

		// Token: 0x0600748B RID: 29835 RVA: 0x0041C794 File Offset: 0x0041A994
		public static int GetModifiedTaxRate(TaxAreaType areaType, NativeArray<int> taxRates, Entity district, BufferLookup<DistrictModifier> policies)
		{
			float num = (float)TaxSystem.GetTaxRate(areaType, taxRates);
			if (policies.HasBuffer(district))
			{
				DynamicBuffer<DistrictModifier> dynamicBuffer = policies[district];
				AreaUtils.ApplyModifier(ref num, dynamicBuffer, DistrictModifierType.LowCommercialTax);
			}
			return (int)math.round(num);
		}

		// Token: 0x0600748C RID: 29836 RVA: 0x0041C7CD File Offset: 0x0041A9CD
		private void EnsureTaxParameterData()
		{
			if (this.m_TaxParameterData.m_TotalTaxLimits.x == this.m_TaxParameterData.m_TotalTaxLimits.y)
			{
				this.m_TaxParameterData = this.m_TaxParameterGroup.GetSingleton<TaxParameterData>();
			}
		}

		// Token: 0x0600748D RID: 29837 RVA: 0x0041C802 File Offset: 0x0041AA02
		public void SetTaxRate(TaxAreaType areaType, int rate)
		{
			this.m_TaxRates[(int)areaType] = rate - this.m_TaxRates[0];
			this.EnsureAreaTaxRateLimits(areaType);
		}

		// Token: 0x0600748E RID: 29838 RVA: 0x0041C828 File Offset: 0x0041AA28
		private void EnsureAreaTaxRateLimits(TaxAreaType areaType)
		{
			switch (areaType)
			{
			case TaxAreaType.Residential:
			{
				int2 @int = this.m_TaxParameterData.m_ResidentialTaxLimits;
				this.m_TaxRates[(int)areaType] = math.min(@int.y, math.max(@int.x, this.GetTaxRate(areaType))) - this.m_TaxRates[0];
				for (int i = 0; i < 5; i++)
				{
					this.EnsureJobLevelTaxRateLimits(i);
				}
				return;
			}
			case TaxAreaType.Commercial:
			{
				int2 @int = this.m_TaxParameterData.m_CommercialTaxLimits;
				this.m_TaxRates[(int)areaType] = math.min(@int.y, math.max(@int.x, this.GetTaxRate(areaType))) - this.m_TaxRates[0];
				ResourceIterator resourceIterator = ResourceIterator.GetIterator();
				while (resourceIterator.Next())
				{
					if (EconomyUtils.IsCommercialResource(resourceIterator.resource))
					{
						this.EnsureResourceTaxRateLimits(areaType, resourceIterator.resource);
					}
				}
				return;
			}
			case TaxAreaType.Industrial:
			{
				int2 @int = this.m_TaxParameterData.m_IndustrialTaxLimits;
				this.m_TaxRates[(int)areaType] = math.min(@int.y, math.max(@int.x, this.GetTaxRate(areaType))) - this.m_TaxRates[0];
				ResourceIterator resourceIterator = ResourceIterator.GetIterator();
				while (resourceIterator.Next())
				{
					ResourceData resourceData;
					if (!base.EntityManager.TryGetComponent(this.m_ResourceSystem.GetPrefab(resourceIterator.resource), out resourceData) || (resourceData.m_IsProduceable && resourceData.m_Weight > 0f))
					{
						this.EnsureResourceTaxRateLimits(areaType, resourceIterator.resource);
					}
				}
				return;
			}
			case TaxAreaType.Office:
			{
				int2 @int = this.m_TaxParameterData.m_OfficeTaxLimits;
				this.m_TaxRates[(int)areaType] = math.min(@int.y, math.max(@int.x, this.GetTaxRate(areaType))) - this.m_TaxRates[0];
				ResourceIterator resourceIterator = ResourceIterator.GetIterator();
				while (resourceIterator.Next())
				{
					if (EconomyUtils.IsOfficeResource(resourceIterator.resource))
					{
						this.EnsureResourceTaxRateLimits(areaType, resourceIterator.resource);
					}
				}
				return;
			}
			default:
				return;
			}
		}

		// Token: 0x0600748F RID: 29839 RVA: 0x0041CA1C File Offset: 0x0041AC1C
		private void EnsureJobLevelTaxRateLimits(int jobLevel)
		{
			this.m_TaxRates[5 + jobLevel] = math.min(this.m_TaxParameterData.m_JobLevelTaxLimits.y, math.max(this.m_TaxParameterData.m_JobLevelTaxLimits.x, this.GetResidentialTaxRate(jobLevel))) - this.GetTaxRate(TaxAreaType.Residential);
		}

		// Token: 0x06007490 RID: 29840 RVA: 0x0041CA70 File Offset: 0x0041AC70
		private void ClampResidentialTaxRates()
		{
			int2 jobLevelTaxRateRange = this.GetJobLevelTaxRateRange();
			int num = 0;
			if (jobLevelTaxRateRange.x > 0)
			{
				num = jobLevelTaxRateRange.x;
			}
			else if (jobLevelTaxRateRange.y < 0)
			{
				num = jobLevelTaxRateRange.y;
			}
			if (num != 0)
			{
				ref NativeArray<int> ptr = ref this.m_TaxRates;
				ptr[1] = ptr[1] + num;
				for (int i = 0; i < 5; i++)
				{
					ptr = ref this.m_TaxRates;
					int num2 = 5 + i;
					ptr[num2] -= num;
				}
			}
		}

		// Token: 0x06007491 RID: 29841 RVA: 0x0041CAEC File Offset: 0x0041ACEC
		private int2 GetJobLevelTaxRateRange()
		{
			int2 @int = new int2(int.MaxValue, int.MinValue);
			for (int i = 0; i < 5; i++)
			{
				int num = this.m_TaxRates[5 + i];
				@int.x = math.min(@int.x, num);
				@int.y = math.max(@int.y, num);
			}
			return @int;
		}

		// Token: 0x06007492 RID: 29842 RVA: 0x0041CB4C File Offset: 0x0041AD4C
		private void EnsureResourceTaxRateLimits(TaxAreaType areaType, Resource resource)
		{
			switch (areaType)
			{
			case TaxAreaType.Commercial:
			{
				int num = this.GetTaxRate(TaxAreaType.Commercial);
				this.m_TaxRates[10 + EconomyUtils.GetResourceIndex(resource)] = math.min(this.m_TaxParameterData.m_ResourceTaxLimits.y, math.max(this.m_TaxParameterData.m_ResourceTaxLimits.x, this.GetCommercialTaxRate(resource))) - num;
				return;
			}
			case TaxAreaType.Industrial:
			{
				int num = this.GetTaxRate(TaxAreaType.Industrial);
				this.m_TaxRates[51 + EconomyUtils.GetResourceIndex(resource)] = math.min(this.m_TaxParameterData.m_ResourceTaxLimits.y, math.max(this.m_TaxParameterData.m_ResourceTaxLimits.x, this.GetIndustrialTaxRate(resource))) - num;
				return;
			}
			case TaxAreaType.Office:
			{
				int num = this.GetTaxRate(TaxAreaType.Office);
				this.m_TaxRates[51 + EconomyUtils.GetResourceIndex(resource)] = math.min(this.m_TaxParameterData.m_ResourceTaxLimits.y, math.max(this.m_TaxParameterData.m_ResourceTaxLimits.x, this.GetOfficeTaxRate(resource))) - num;
				return;
			}
			default:
				return;
			}
		}

		// Token: 0x06007493 RID: 29843 RVA: 0x0041CC60 File Offset: 0x0041AE60
		private void ClampResourceTaxRates(TaxAreaType areaType)
		{
			int2 resourceTaxRateRange = this.GetResourceTaxRateRange(areaType);
			int num = 0;
			if (resourceTaxRateRange.x > 0)
			{
				num = resourceTaxRateRange.x;
			}
			else if (resourceTaxRateRange.y < 0)
			{
				num = resourceTaxRateRange.y;
			}
			if (num != 0)
			{
				ref NativeArray<int> ptr = ref this.m_TaxRates;
				ptr[(int)areaType] = ptr[(int)areaType] + num;
				int zeroOffset = this.GetZeroOffset(areaType);
				ResourcePrefabs prefabs = this.m_ResourceSystem.GetPrefabs();
				ResourceIterator iterator = ResourceIterator.GetIterator();
				while (iterator.Next())
				{
					Entity entity = prefabs[iterator.resource];
					TaxableResourceData taxableResourceData;
					if (base.EntityManager.TryGetComponent(entity, out taxableResourceData) && taxableResourceData.Contains(areaType))
					{
						ptr = ref this.m_TaxRates;
						int num2 = zeroOffset + EconomyUtils.GetResourceIndex(iterator.resource);
						ptr[num2] -= num;
					}
				}
			}
		}

		// Token: 0x06007494 RID: 29844 RVA: 0x0041CD3C File Offset: 0x0041AF3C
		private int2 GetResourceTaxRateRange(TaxAreaType areaType)
		{
			int2 @int = new int2(int.MaxValue, int.MinValue);
			ResourcePrefabs prefabs = this.m_ResourceSystem.GetPrefabs();
			ResourceIterator iterator = ResourceIterator.GetIterator();
			int zeroOffset = this.GetZeroOffset(areaType);
			while (iterator.Next())
			{
				Entity entity = prefabs[iterator.resource];
				TaxableResourceData taxableResourceData;
				if (base.EntityManager.TryGetComponent(entity, out taxableResourceData) && taxableResourceData.Contains(areaType))
				{
					int num = this.m_TaxRates[zeroOffset + EconomyUtils.GetResourceIndex(iterator.resource)];
					@int.x = math.min(@int.x, num);
					@int.y = math.max(@int.y, num);
				}
			}
			return @int;
		}

		// Token: 0x06007495 RID: 29845 RVA: 0x0041CDEC File Offset: 0x0041AFEC
		private int GetZeroOffset(TaxAreaType areaType)
		{
			if (areaType == TaxAreaType.Commercial)
			{
				return 10;
			}
			if (areaType - TaxAreaType.Industrial > 1)
			{
				throw new ArgumentOutOfRangeException("areaType", areaType, null);
			}
			return 51;
		}

		// Token: 0x06007496 RID: 29846 RVA: 0x0041CE11 File Offset: 0x0041B011
		public int GetResidentialTaxRate(int jobLevel)
		{
			return TaxSystem.GetResidentialTaxRate(jobLevel, this.m_TaxRates);
		}

		// Token: 0x06007497 RID: 29847 RVA: 0x0041CE1F File Offset: 0x0041B01F
		public static int GetResidentialTaxRate(int jobLevel, NativeArray<int> taxRates)
		{
			return TaxSystem.GetTaxRate(TaxAreaType.Residential, taxRates) + taxRates[5 + jobLevel];
		}

		// Token: 0x06007498 RID: 29848 RVA: 0x0041CE33 File Offset: 0x0041B033
		public void SetResidentialTaxRate(int jobLevel, int rate)
		{
			this.m_TaxRates[5 + jobLevel] = rate - this.GetTaxRate(TaxAreaType.Residential);
			this.EnsureJobLevelTaxRateLimits(jobLevel);
			this.ClampResidentialTaxRates();
		}

		// Token: 0x06007499 RID: 29849 RVA: 0x0041CE59 File Offset: 0x0041B059
		public int GetCommercialTaxRate(Resource resource)
		{
			return TaxSystem.GetCommercialTaxRate(resource, this.m_TaxRates);
		}

		// Token: 0x0600749A RID: 29850 RVA: 0x0041CE67 File Offset: 0x0041B067
		public static int GetCommercialTaxRate(Resource resource, NativeArray<int> taxRates)
		{
			return TaxSystem.GetTaxRate(TaxAreaType.Commercial, taxRates) + taxRates[10 + EconomyUtils.GetResourceIndex(resource)];
		}

		// Token: 0x0600749B RID: 29851 RVA: 0x0041CE81 File Offset: 0x0041B081
		public int GetModifiedCommercialTaxRate(Resource resource, Entity district, BufferLookup<DistrictModifier> policies)
		{
			return TaxSystem.GetModifiedCommercialTaxRate(resource, this.m_TaxRates, district, policies);
		}

		// Token: 0x0600749C RID: 29852 RVA: 0x0041CE91 File Offset: 0x0041B091
		public static int GetModifiedCommercialTaxRate(Resource resource, NativeArray<int> taxRates, Entity district, BufferLookup<DistrictModifier> policies)
		{
			return TaxSystem.GetModifiedTaxRate(TaxAreaType.Commercial, taxRates, district, policies) + taxRates[10 + EconomyUtils.GetResourceIndex(resource)];
		}

		// Token: 0x0600749D RID: 29853 RVA: 0x0041CEAD File Offset: 0x0041B0AD
		public void SetCommercialTaxRate(Resource resource, int rate)
		{
			this.m_TaxRates[10 + EconomyUtils.GetResourceIndex(resource)] = rate - this.GetTaxRate(TaxAreaType.Commercial);
			this.EnsureResourceTaxRateLimits(TaxAreaType.Commercial, resource);
			this.ClampResourceTaxRates(TaxAreaType.Commercial);
		}

		// Token: 0x0600749E RID: 29854 RVA: 0x0041CEDB File Offset: 0x0041B0DB
		public int GetIndustrialTaxRate(Resource resource)
		{
			return TaxSystem.GetIndustrialTaxRate(resource, this.m_TaxRates);
		}

		// Token: 0x0600749F RID: 29855 RVA: 0x0041CEE9 File Offset: 0x0041B0E9
		public static int GetIndustrialTaxRate(Resource resource, NativeArray<int> taxRates)
		{
			return TaxSystem.GetTaxRate(TaxAreaType.Industrial, taxRates) + taxRates[51 + EconomyUtils.GetResourceIndex(resource)];
		}

		// Token: 0x060074A0 RID: 29856 RVA: 0x0041CF03 File Offset: 0x0041B103
		public void SetIndustrialTaxRate(Resource resource, int rate)
		{
			this.m_TaxRates[51 + EconomyUtils.GetResourceIndex(resource)] = rate - this.GetTaxRate(TaxAreaType.Industrial);
			this.EnsureResourceTaxRateLimits(TaxAreaType.Industrial, resource);
			this.ClampResourceTaxRates(TaxAreaType.Industrial);
		}

		// Token: 0x060074A1 RID: 29857 RVA: 0x0041CF31 File Offset: 0x0041B131
		public int GetOfficeTaxRate(Resource resource)
		{
			return TaxSystem.GetOfficeTaxRate(resource, this.m_TaxRates);
		}

		// Token: 0x060074A2 RID: 29858 RVA: 0x0041CF3F File Offset: 0x0041B13F
		public static int GetOfficeTaxRate(Resource resource, NativeArray<int> taxRates)
		{
			return TaxSystem.GetTaxRate(TaxAreaType.Office, taxRates) + taxRates[51 + EconomyUtils.GetResourceIndex(resource)];
		}

		// Token: 0x060074A3 RID: 29859 RVA: 0x0041CF59 File Offset: 0x0041B159
		public void SetOfficeTaxRate(Resource resource, int rate)
		{
			this.m_TaxRates[51 + EconomyUtils.GetResourceIndex(resource)] = rate - this.GetTaxRate(TaxAreaType.Office);
			this.EnsureResourceTaxRateLimits(TaxAreaType.Office, resource);
			this.ClampResourceTaxRates(TaxAreaType.Office);
		}

		// Token: 0x060074A4 RID: 29860 RVA: 0x0007B553 File Offset: 0x00079753
		public int GetTaxRateEffect(TaxAreaType areaType, int taxRate)
		{
			return 0;
		}

		// Token: 0x060074A5 RID: 29861 RVA: 0x0041CF87 File Offset: 0x0041B187
		public int GetEstimatedTaxAmount(TaxAreaType areaType, TaxResultType resultType, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats)
		{
			return TaxSystem.GetEstimatedTaxAmount(areaType, resultType, statisticsLookup, stats, this.m_TaxRates);
		}

		// Token: 0x060074A6 RID: 29862 RVA: 0x0041CF9C File Offset: 0x0041B19C
		public static int GetEstimatedTaxAmount(TaxAreaType areaType, TaxResultType resultType, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats, NativeArray<int> taxRates)
		{
			int num = 0;
			switch (areaType)
			{
			case TaxAreaType.Residential:
			{
				for (int i = 0; i < 5; i++)
				{
					int estimatedResidentialTaxIncome = TaxSystem.GetEstimatedResidentialTaxIncome(i, statisticsLookup, stats, taxRates);
					if (TaxSystem.MatchesResultType(estimatedResidentialTaxIncome, resultType))
					{
						num += estimatedResidentialTaxIncome;
					}
				}
				return num;
			}
			case TaxAreaType.Commercial:
			{
				ResourceIterator resourceIterator = ResourceIterator.GetIterator();
				while (resourceIterator.Next())
				{
					int estimatedCommercialTaxIncome = TaxSystem.GetEstimatedCommercialTaxIncome(resourceIterator.resource, statisticsLookup, stats, taxRates);
					if (TaxSystem.MatchesResultType(estimatedCommercialTaxIncome, resultType))
					{
						num += estimatedCommercialTaxIncome;
					}
				}
				return num;
			}
			case TaxAreaType.Industrial:
			{
				ResourceIterator resourceIterator = ResourceIterator.GetIterator();
				while (resourceIterator.Next())
				{
					int estimatedIndustrialTaxIncome = TaxSystem.GetEstimatedIndustrialTaxIncome(resourceIterator.resource, statisticsLookup, stats, taxRates);
					if (TaxSystem.MatchesResultType(estimatedIndustrialTaxIncome, resultType))
					{
						num += estimatedIndustrialTaxIncome;
					}
				}
				return num;
			}
			case TaxAreaType.Office:
			{
				ResourceIterator resourceIterator = ResourceIterator.GetIterator();
				while (resourceIterator.Next())
				{
					int estimatedOfficeTaxIncome = TaxSystem.GetEstimatedOfficeTaxIncome(resourceIterator.resource, statisticsLookup, stats, taxRates);
					if (TaxSystem.MatchesResultType(estimatedOfficeTaxIncome, resultType))
					{
						num += estimatedOfficeTaxIncome;
					}
				}
				return num;
			}
			default:
				return 0;
			}
		}

		// Token: 0x060074A7 RID: 29863 RVA: 0x0041D088 File Offset: 0x0041B288
		private static bool MatchesResultType(int amount, TaxResultType resultType)
		{
			return resultType == TaxResultType.Any || (resultType == TaxResultType.Income && amount > 0) || (resultType == TaxResultType.Expense && amount < 0);
		}

		// Token: 0x060074A8 RID: 29864 RVA: 0x0041D0A1 File Offset: 0x0041B2A1
		public int GetEstimatedResidentialTaxIncome(int jobLevel, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats)
		{
			return TaxSystem.GetEstimatedResidentialTaxIncome(jobLevel, statisticsLookup, stats, this.m_TaxRates);
		}

		// Token: 0x060074A9 RID: 29865 RVA: 0x0041D0B1 File Offset: 0x0041B2B1
		public int GetEstimatedCommercialTaxIncome(Resource resource, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats)
		{
			return TaxSystem.GetEstimatedCommercialTaxIncome(resource, statisticsLookup, stats, this.m_TaxRates);
		}

		// Token: 0x060074AA RID: 29866 RVA: 0x0041D0C1 File Offset: 0x0041B2C1
		public int GetEstimatedIndustrialTaxIncome(Resource resource, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats)
		{
			return TaxSystem.GetEstimatedIndustrialTaxIncome(resource, statisticsLookup, stats, this.m_TaxRates);
		}

		// Token: 0x060074AB RID: 29867 RVA: 0x0041D0D1 File Offset: 0x0041B2D1
		public int GetEstimatedOfficeTaxIncome(Resource resource, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats)
		{
			return TaxSystem.GetEstimatedOfficeTaxIncome(resource, statisticsLookup, stats, this.m_TaxRates);
		}

		// Token: 0x060074AC RID: 29868 RVA: 0x0041D0E1 File Offset: 0x0041B2E1
		public static int GetEstimatedResidentialTaxIncome(int jobLevel, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats, NativeArray<int> taxRates)
		{
			return (int)((long)TaxSystem.GetResidentialTaxRate(jobLevel, taxRates) * (long)CityStatisticsSystem.GetStatisticValue(statisticsLookup, stats, StatisticType.ResidentialTaxableIncome, jobLevel) / 100L);
		}

		// Token: 0x060074AD RID: 29869 RVA: 0x0041D0FC File Offset: 0x0041B2FC
		public static int GetEstimatedCommercialTaxIncome(Resource resource, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats, NativeArray<int> taxRates)
		{
			return (int)((long)TaxSystem.GetCommercialTaxRate(resource, taxRates) * (long)CityStatisticsSystem.GetStatisticValue(statisticsLookup, stats, StatisticType.CommercialTaxableIncome, EconomyUtils.GetResourceIndex(resource)) / 100L);
		}

		// Token: 0x060074AE RID: 29870 RVA: 0x0041D11C File Offset: 0x0041B31C
		public static int GetEstimatedIndustrialTaxIncome(Resource resource, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats, NativeArray<int> taxRates)
		{
			return (int)((long)TaxSystem.GetIndustrialTaxRate(resource, taxRates) * (long)CityStatisticsSystem.GetStatisticValue(statisticsLookup, stats, StatisticType.IndustrialTaxableIncome, EconomyUtils.GetResourceIndex(resource)) / 100L);
		}

		// Token: 0x060074AF RID: 29871 RVA: 0x0041D13C File Offset: 0x0041B33C
		public static int GetEstimatedOfficeTaxIncome(Resource resource, NativeParallelHashMap<CityStatisticsSystem.StatisticsKey, Entity> statisticsLookup, BufferLookup<CityStatistic> stats, NativeArray<int> taxRates)
		{
			return (int)((long)TaxSystem.GetOfficeTaxRate(resource, taxRates) * (long)CityStatisticsSystem.GetStatisticValue(statisticsLookup, stats, StatisticType.OfficeTaxableIncome, EconomyUtils.GetResourceIndex(resource)) / 100L);
		}

		// Token: 0x060074B0 RID: 29872 RVA: 0x0041D15C File Offset: 0x0041B35C
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			entityQueryBuilder.Dispose();
		}

		// Token: 0x060074B1 RID: 29873 RVA: 0x0041D17D File Offset: 0x0041B37D
		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref base.CheckedStateRef);
		}

		// Token: 0x060074B2 RID: 29874 RVA: 0x00006FBB File Offset: 0x000051BB
		[Preserve]
		public TaxSystem()
		{
		}

		// Token: 0x0400B6FC RID: 46844
		public static readonly int kUpdatesPerDay = 32;

		// Token: 0x0400B6FD RID: 46845
		private NativeArray<int> m_TaxRates;

		// Token: 0x0400B6FE RID: 46846
		private EntityQuery m_ResidentialTaxPayerGroup;

		// Token: 0x0400B6FF RID: 46847
		private EntityQuery m_CommercialTaxPayerGroup;

		// Token: 0x0400B700 RID: 46848
		private EntityQuery m_IndustrialTaxPayerGroup;

		// Token: 0x0400B701 RID: 46849
		private EntityQuery m_TaxParameterGroup;

		// Token: 0x0400B702 RID: 46850
		private EntityQuery m_GameModeSettingQuery;

		// Token: 0x0400B703 RID: 46851
		private CityStatisticsSystem m_CityStatisticsSystem;

		// Token: 0x0400B704 RID: 46852
		private SimulationSystem m_SimulationSystem;

		// Token: 0x0400B705 RID: 46853
		private ResourceSystem m_ResourceSystem;

		// Token: 0x0400B706 RID: 46854
		private TaxParameterData m_TaxParameterData;

		// Token: 0x0400B707 RID: 46855
		private float3 m_TaxPaidMultiplier;

		// Token: 0x0400B708 RID: 46856
		private JobHandle m_Readers;

		// Token: 0x0400B709 RID: 46857
		private TaxSystem.TypeHandle __TypeHandle;

		// Token: 0x020017FD RID: 6141
		[BurstCompile]
		private struct PayTaxJob : IJobChunk
		{
            // Token: 0x060074B4 RID: 29876 RVA: 0x0041D1AC File Offset: 0x0041B3AC
            public SmallCity<SCCompanyFinance> m_SmallCityFinance;
            private void PayTax(ref TaxPayer taxPayer, Entity entity, DynamicBuffer<Resources> resources, IncomeSource taxType, NativeQueue<StatisticsEvent>.ParallelWriter statisticsEventQueue)
			{
				int tax = TaxSystem.GetTax(taxPayer);
				int num = (int)math.round(this.m_PaidMultiplier * (float)tax);
                if (taxType != IncomeSource.TaxResidential)
                    m_SmallCityFinance.Get().AddMoney(entity, num, FinanceType.Taxes, resources);
                else
                    EconomyUtils.AddResources(Resource.Money, -num, resources);
                if (taxType == IncomeSource.TaxResidential)
				{
					int num2 = 0;
					if (this.m_HouseholdCitizens.HasBuffer(entity))
					{
						DynamicBuffer<HouseholdCitizen> dynamicBuffer = this.m_HouseholdCitizens[entity];
						for (int i = 0; i < dynamicBuffer.Length; i++)
						{
							Entity citizen = dynamicBuffer[i].m_Citizen;
							if (this.m_Workers.HasComponent(citizen))
							{
								num2 = (int)this.m_Workers[citizen].m_Level;
								break;
							}
						}
					}
					statisticsEventQueue.Enqueue(new StatisticsEvent
					{
						m_Statistic = StatisticType.ResidentialTaxableIncome,
						m_Change = (float)(taxPayer.m_UntaxedIncome * TaxSystem.kUpdatesPerDay),
						m_Parameter = num2
					});
				}
				else
				{
					int num3 = 0;
					StatisticType statisticType = ((taxType == IncomeSource.TaxCommercial) ? StatisticType.CommercialTaxableIncome : StatisticType.IndustrialTaxableIncome);
					if (this.m_Prefabs.HasComponent(entity))
					{
						Entity prefab = this.m_Prefabs[entity].m_Prefab;
						if (this.m_ProcessDatas.HasComponent(prefab))
						{
							Resource resource = this.m_ProcessDatas[prefab].m_Output.m_Resource;
							num3 = EconomyUtils.GetResourceIndex(resource);
							if (statisticType == StatisticType.IndustrialTaxableIncome && this.m_ResourceDatas[this.m_ResourcePrefabs[resource]].m_Weight == 0f)
							{
								taxType = IncomeSource.TaxOffice;
								statisticType = StatisticType.OfficeTaxableIncome;
							}
						}
					}
					statisticsEventQueue.Enqueue(new StatisticsEvent
					{
						m_Statistic = statisticType,
						m_Change = (float)(taxPayer.m_UntaxedIncome * TaxSystem.kUpdatesPerDay),
						m_Parameter = num3
					});
				}
				taxPayer.m_UntaxedIncome = 0;
				taxPayer.m_AverageTaxPaid = tax * TaxSystem.kUpdatesPerDay;
			}

			// Token: 0x060074B5 RID: 29877 RVA: 0x0041D368 File Offset: 0x0041B568
			public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				if (chunk.GetSharedComponent<UpdateFrame>(this.m_UpdateFrameType).m_Index != this.m_UpdateFrameIndex)
				{
					return;
				}
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				NativeArray<TaxPayer> nativeArray2 = chunk.GetNativeArray<TaxPayer>(ref this.m_TaxPayerType);
				BufferAccessor<Resources> bufferAccessor = chunk.GetBufferAccessor<Resources>(ref this.m_ResourceType);
				for (int i = 0; i < nativeArray.Length; i++)
				{
					TaxPayer taxPayer = nativeArray2[i];
					DynamicBuffer<Resources> dynamicBuffer = bufferAccessor[i];
					if (taxPayer.m_UntaxedIncome != 0)
					{
						this.PayTax(ref taxPayer, nativeArray[i], dynamicBuffer, this.m_Type, this.m_StatisticsEventQueue);
						nativeArray2[i] = taxPayer;
					}
				}
			}

			// Token: 0x060074B6 RID: 29878 RVA: 0x0041D40D File Offset: 0x0041B60D
			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			// Token: 0x0400B70A RID: 46858
			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			// Token: 0x0400B70B RID: 46859
			public ComponentTypeHandle<TaxPayer> m_TaxPayerType;

			// Token: 0x0400B70C RID: 46860
			[ReadOnly]
			public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;

			// Token: 0x0400B70D RID: 46861
			public BufferTypeHandle<Resources> m_ResourceType;

			// Token: 0x0400B70E RID: 46862
			[ReadOnly]
			public BufferLookup<HouseholdCitizen> m_HouseholdCitizens;

			// Token: 0x0400B70F RID: 46863
			[ReadOnly]
			public ComponentLookup<Worker> m_Workers;

			// Token: 0x0400B710 RID: 46864
			[ReadOnly]
			public ComponentLookup<PrefabRef> m_Prefabs;

			// Token: 0x0400B711 RID: 46865
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> m_ProcessDatas;

			// Token: 0x0400B712 RID: 46866
			[ReadOnly]
			public ComponentLookup<ResourceData> m_ResourceDatas;

			// Token: 0x0400B713 RID: 46867
			[ReadOnly]
			public ResourcePrefabs m_ResourcePrefabs;

			// Token: 0x0400B714 RID: 46868
			public uint m_UpdateFrameIndex;

			// Token: 0x0400B715 RID: 46869
			public IncomeSource m_Type;

			// Token: 0x0400B716 RID: 46870
			public float m_PaidMultiplier;

			// Token: 0x0400B717 RID: 46871
			public NativeQueue<StatisticsEvent>.ParallelWriter m_StatisticsEventQueue;
		}

		// Token: 0x020017FE RID: 6142
		private struct TypeHandle
		{
			// Token: 0x060074B7 RID: 29879 RVA: 0x0041D41C File Offset: 0x0041B61C
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Agents_TaxPayer_RW_ComponentTypeHandle = state.GetComponentTypeHandle<TaxPayer>(false);
				this.__Game_Economy_Resources_RW_BufferTypeHandle = state.GetBufferTypeHandle<Resources>(false);
				this.__Game_Citizens_HouseholdCitizen_RO_BufferLookup = state.GetBufferLookup<HouseholdCitizen>(true);
				this.__Game_Prefabs_PrefabRef_RO_ComponentLookup = state.GetComponentLookup<PrefabRef>(true);
				this.__Game_Prefabs_IndustrialProcessData_RO_ComponentLookup = state.GetComponentLookup<IndustrialProcessData>(true);
				this.__Game_Citizens_Worker_RO_ComponentLookup = state.GetComponentLookup<Worker>(true);
				this.__Game_Prefabs_ResourceData_RO_ComponentLookup = state.GetComponentLookup<ResourceData>(true);
			}

			// Token: 0x0400B718 RID: 46872
			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			// Token: 0x0400B719 RID: 46873
			public ComponentTypeHandle<TaxPayer> __Game_Agents_TaxPayer_RW_ComponentTypeHandle;

			// Token: 0x0400B71A RID: 46874
			public BufferTypeHandle<Resources> __Game_Economy_Resources_RW_BufferTypeHandle;

			// Token: 0x0400B71B RID: 46875
			[ReadOnly]
			public BufferLookup<HouseholdCitizen> __Game_Citizens_HouseholdCitizen_RO_BufferLookup;

			// Token: 0x0400B71C RID: 46876
			[ReadOnly]
			public ComponentLookup<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentLookup;

			// Token: 0x0400B71D RID: 46877
			[ReadOnly]
			public ComponentLookup<IndustrialProcessData> __Game_Prefabs_IndustrialProcessData_RO_ComponentLookup;

			// Token: 0x0400B71E RID: 46878
			[ReadOnly]
			public ComponentLookup<Worker> __Game_Citizens_Worker_RO_ComponentLookup;

			// Token: 0x0400B71F RID: 46879
			[ReadOnly]
			public ComponentLookup<ResourceData> __Game_Prefabs_ResourceData_RO_ComponentLookup;
		}
	}
}

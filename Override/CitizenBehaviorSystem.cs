using System;
using System.Runtime.CompilerServices;
using Colossal.Collections;
using Colossal.Entities;
using Colossal.Serialization.Entities;
using Game.Agents;
using Game.Areas;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Debug;
using Game.Economy;
using Game.Events;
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

namespace BitulaMod.Override {
	public partial class CitizenBehaviorSystem : GameSystemBase
	{
		public override int GetUpdateInterval(SystemUpdatePhase phase)
		{
			return 16;
		}

		public override int GetUpdateOffset(SystemUpdatePhase phase)
		{
			return 11;
		}

		public static float2 GetSleepTime(Entity entity, Citizen citizen, ref EconomyParameterData economyParameters, bool isWorker, Worker worker, bool isStudent, Game.Citizens.Student student)
		{
			CitizenAge age = citizen.GetAge();
			float2 @float = new float2(0.875f, 0.175f);
			float num = @float.y - @float.x;
			Unity.Mathematics.Random pseudoRandom = citizen.GetPseudoRandom(CitizenPseudoRandom.SleepOffset);
			@float += pseudoRandom.NextFloat(0f, 0.2f);
			if (age == CitizenAge.Elderly)
			{
				@float -= 0.05f;
			}
			if (age == CitizenAge.Child)
			{
				@float -= 0.1f;
			}
			if (age == CitizenAge.Teen)
			{
				@float += 0.05f;
			}
			@float = math.frac(@float);
			float2 float2;
			if (isWorker)
			{
				float2 = WorkerSystem.GetTimeToWork(citizen, worker, ref economyParameters, true);
			}
			else
			{
				if (!isStudent)
				{
					return @float;
				}
				float2 = StudentSystem.GetTimeToStudy(citizen, student, ref economyParameters);
			}
			if (float2.x < float2.y)
			{
				if (@float.x > @float.y && float2.y > @float.x)
				{
					@float += float2.y - @float.x;
				}
				else if (@float.y > float2.x)
				{
					@float += 1f - (@float.y - float2.x);
				}
			}
			else
			{
				@float = new float2(float2.y, float2.y + num);
			}
			@float = math.frac(@float);
			return @float;
		}

		public static bool IsSleepTime(Entity entity, Citizen citizen, ref EconomyParameterData economyParameters, float normalizedTime, bool isWorker, Worker worker, bool isStudent, Game.Citizens.Student student)
		{
			float2 sleepTime = CitizenBehaviorSystem.GetSleepTime(entity, citizen, ref economyParameters, isWorker, worker, isStudent, student);
			if (sleepTime.y < sleepTime.x)
			{
				return normalizedTime > sleepTime.x || normalizedTime < sleepTime.y;
			}
			return normalizedTime > sleepTime.x && normalizedTime < sleepTime.y;
		}

		public NativeQueue<Entity>.ParallelWriter GetCarReserveQueue(out JobHandle deps)
		{
			deps = this.m_CarReserveWriters;
			return this.m_ParallelCarReserveQueue;
		}

		public void AddCarReserveWriter(JobHandle writer)
		{
			this.m_CarReserveWriters = JobHandle.CombineDependencies(this.m_CarReserveWriters, writer);
		}

		public static int GetSeekIndex(int quality, int counter)
		{
			return quality * 16 + counter;
		}

		public NativeArray<int> GetSeekCounts()
		{
			this.m_SeekDeps.Complete();
			return this.m_SeekCounts;
		}

		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			this.m_LeisureDecisionCounter = new DebugWatchDistribution(false, false);
			this.m_SeekQueue = new NativeQueue<int>(Allocator.Persistent);
			this.m_SeekCounts = new NativeArray<int>(256, Allocator.Persistent, NativeArrayOptions.ClearMemory);
			this.m_SimulationSystem = base.World.GetOrCreateSystemManaged<SimulationSystem>();
			this.m_TimeSystem = base.World.GetOrCreateSystemManaged<TimeSystem>();
			this.m_EndFrameBarrier = base.World.GetOrCreateSystemManaged<EndFrameBarrier>();
			this.m_AreaVisitorEventSystem = base.World.GetOrCreateSystemManaged<AreaVisitorEventSystem>();
			this.m_LocationVisitorSystem = base.World.GetOrCreateSystemManaged<LocationVisitorSystem>();
			this.m_CarReserveQueue = new NativeQueue<Entity>(Allocator.Persistent);
			this.m_ParallelCarReserveQueue = this.m_CarReserveQueue.AsParallelWriter();
			this.m_EconomyParameterQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<EconomyParameterData>() });
			this.m_LeisureParameterQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<LeisureParametersData>() });
			this.m_PopulationQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<Population>() });
			this.m_CitizenQuery = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadWrite<Citizen>(),
				ComponentType.Exclude<TravelPurpose>(),
				ComponentType.Exclude<ResourceBuyer>(),
				ComponentType.Exclude<EngagedInActivity>(),
				ComponentType.ReadOnly<CurrentBuilding>(),
				ComponentType.ReadOnly<HouseholdMember>(),
				ComponentType.ReadOnly<UpdateFrame>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>()
			});
			this.m_OutsideConnectionQuery = base.GetEntityQuery(new ComponentType[]
			{
				ComponentType.ReadOnly<Game.Objects.OutsideConnection>(),
				ComponentType.Exclude<Game.Objects.ElectricityOutsideConnection>(),
				ComponentType.Exclude<Game.Objects.WaterPipeOutsideConnection>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>()
			});
			this.m_TimeDataQuery = base.GetEntityQuery(new ComponentType[] { ComponentType.ReadOnly<TimeData>() });
			this.m_HouseholdArchetype = base.World.EntityManager.CreateArchetype(new ComponentType[]
			{
				ComponentType.ReadWrite<Household>(),
				ComponentType.ReadWrite<HouseholdNeed>(),
				ComponentType.ReadWrite<HouseholdCitizen>(),
				ComponentType.ReadWrite<TaxPayer>(),
				ComponentType.ReadWrite<Game.Economy.Resources>(),
				ComponentType.ReadWrite<UpdateFrame>(),
				ComponentType.ReadWrite<Created>()
			});
			base.RequireForUpdate(this.m_CitizenQuery);
			base.RequireForUpdate(this.m_EconomyParameterQuery);
			base.RequireForUpdate(this.m_LeisureParameterQuery);
			base.RequireForUpdate(this.m_TimeDataQuery);
			base.RequireForUpdate(this.m_PopulationQuery);
		}

		protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
		{
			base.OnGamePreload(purpose, mode);
			this.m_SeekDeps.Complete();
			this.m_SeekQueue.Clear();
			for (int i = 0; i < this.m_SeekCounts.Length; i++)
			{
				this.m_SeekCounts[i] = 0;
			}
		}

		[Preserve]
		protected override void OnDestroy()
		{
			this.m_CarReserveQueue.Dispose();
			this.m_LeisureDecisionCounter.Dispose();
			this.m_SeekDeps.Complete();
			this.m_SeekQueue.Dispose();
			this.m_SeekCounts.Dispose();
			base.OnDestroy();
		}

		[Preserve]
		protected override void OnUpdate()
		{
			uint updateFrameWithInterval = SimulationUtils.GetUpdateFrameWithInterval(this.m_SimulationSystem.frameIndex, (uint)this.GetUpdateInterval(SystemUpdatePhase.GameSimulation), 16);
			NativeQueue<Entity> nativeQueue = new NativeQueue<Entity>(Allocator.TempJob);
			NativeQueue<Entity> nativeQueue2 = new NativeQueue<Entity>(Allocator.TempJob);
			this.m_CitizenQuery.ResetFilter();
			this.m_CitizenQuery.AddSharedComponentFilter<UpdateFrame>(new UpdateFrame(updateFrameWithInterval));
			float num = 150f;
			ParkingParametersData parkingParametersData;
			if (this.__query_963917315_0.TryGetSingleton<ParkingParametersData>(out parkingParametersData) && parkingParametersData.m_MaxParkingSearchDistance > 0f)
			{
				num = parkingParametersData.m_MaxParkingSearchDistance;
			}
			NativeQueue<int> nativeQueue3 = default(NativeQueue<int>);
			JobHandle jobHandle = default(JobHandle);
			NativeQueue<int>.ParallelWriter parallelWriter;
			if (this.m_LeisureDecisionCounter.IsEnabled)
			{
				parallelWriter = this.m_LeisureDecisionCounter.GetQueue(false, out jobHandle).AsParallelWriter();
			}
			else
			{
				nativeQueue3 = new NativeQueue<int>(Allocator.TempJob);
				parallelWriter = nativeQueue3.AsParallelWriter();
			}
			CitizenBehaviorSystem.CitizenAITickJob citizenAITickJob = default(CitizenBehaviorSystem.CitizenAITickJob);
			citizenAITickJob.m_CitizenType = InternalCompilerInterface.GetComponentTypeHandle<Citizen>(ref this.__TypeHandle.__Game_Citizens_Citizen_RW_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_CurrentBuildingType = InternalCompilerInterface.GetComponentTypeHandle<CurrentBuilding>(ref this.__TypeHandle.__Game_Citizens_CurrentBuilding_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_HouseholdMemberType = InternalCompilerInterface.GetComponentTypeHandle<HouseholdMember>(ref this.__TypeHandle.__Game_Citizens_HouseholdMember_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_HealthProblemType = InternalCompilerInterface.GetComponentTypeHandle<HealthProblem>(ref this.__TypeHandle.__Game_Citizens_HealthProblem_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_TripType = InternalCompilerInterface.GetBufferTypeHandle<TripNeeded>(ref this.__TypeHandle.__Game_Citizens_TripNeeded_RW_BufferTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_LeisureType = InternalCompilerInterface.GetComponentTypeHandle<Leisure>(ref this.__TypeHandle.__Game_Citizens_Leisure_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_CriminalType = InternalCompilerInterface.GetComponentTypeHandle<Criminal>(ref this.__TypeHandle.__Game_Citizens_Criminal_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_WorkerType = InternalCompilerInterface.GetComponentTypeHandle<Worker>(ref this.__TypeHandle.__Game_Citizens_Worker_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_StudentType = InternalCompilerInterface.GetComponentTypeHandle<Game.Citizens.Student>(ref this.__TypeHandle.__Game_Citizens_Student_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_AttendingMeetingType = InternalCompilerInterface.GetComponentTypeHandle<AttendingMeeting>(ref this.__TypeHandle.__Game_Citizens_AttendingMeeting_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_CarKeeperType = InternalCompilerInterface.GetComponentTypeHandle<CarKeeper>(ref this.__TypeHandle.__Game_Citizens_CarKeeper_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_LeisureSeekerCooldownType = InternalCompilerInterface.GetComponentTypeHandle<LeisureSeekerCooldown>(ref this.__TypeHandle.__Game_Citizens_LeisureSeekerCooldown_RW_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_AreaVisitorType = InternalCompilerInterface.GetComponentTypeHandle<AreaVisitor>(ref this.__TypeHandle.__Game_Citizens_AreaVisitor_RO_ComponentTypeHandle,ref  base.CheckedStateRef);
			citizenAITickJob.m_HouseholdNeeds = InternalCompilerInterface.GetComponentLookup<HouseholdNeed>(ref this.__TypeHandle.__Game_Citizens_HouseholdNeed_RW_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_Households = InternalCompilerInterface.GetComponentLookup<Household>(ref this.__TypeHandle.__Game_Citizens_Household_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_PropertyRenters = InternalCompilerInterface.GetComponentLookup<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_Transforms = InternalCompilerInterface.GetComponentLookup<Game.Objects.Transform>(ref this.__TypeHandle.__Game_Objects_Transform_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_MaxParkingSearchDistance = num;
			citizenAITickJob.m_PersonalCars = InternalCompilerInterface.GetComponentLookup<Game.Vehicles.PersonalCar>(ref this.__TypeHandle.__Game_Vehicles_PersonalCar_RW_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_ParkedCarData = InternalCompilerInterface.GetComponentLookup<ParkedCar>(ref this.__TypeHandle.__Game_Vehicles_ParkedCar_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_MovingAway = InternalCompilerInterface.GetComponentLookup<MovingAway>(ref this.__TypeHandle.__Game_Agents_MovingAway_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_TouristHouseholds = InternalCompilerInterface.GetComponentLookup<TouristHousehold>(ref this.__TypeHandle.__Game_Citizens_TouristHousehold_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_HomelessHouseholds = InternalCompilerInterface.GetComponentLookup<HomelessHousehold>(ref this.__TypeHandle.__Game_Citizens_HomelessHousehold_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_OutsideConnections = InternalCompilerInterface.GetComponentLookup<Game.Objects.OutsideConnection>(ref this.__TypeHandle.__Game_Objects_OutsideConnection_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_InDangerData = InternalCompilerInterface.GetComponentLookup<InDanger>(ref this.__TypeHandle.__Game_Events_InDanger_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_Attendees = InternalCompilerInterface.GetBufferLookup<CoordinatedMeetingAttendee>(ref this.__TypeHandle.__Game_Citizens_CoordinatedMeetingAttendee_RO_BufferLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_Meetings = InternalCompilerInterface.GetComponentLookup<CoordinatedMeeting>(ref this.__TypeHandle.__Game_Citizens_CoordinatedMeeting_RW_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_MeetingDatas = InternalCompilerInterface.GetBufferLookup<HaveCoordinatedMeetingData>(ref this.__TypeHandle.__Game_Prefabs_HaveCoordinatedMeetingData_RO_BufferLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_BuildingStudents = InternalCompilerInterface.GetBufferLookup<Game.Buildings.Student>(ref this.__TypeHandle.__Game_Buildings_Student_RO_BufferLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_PopulationData = InternalCompilerInterface.GetComponentLookup<Population>(ref this.__TypeHandle.__Game_City_Population_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_OutsideConnectionDatas = InternalCompilerInterface.GetComponentLookup<OutsideConnectionData>(ref this.__TypeHandle.__Game_Prefabs_OutsideConnectionData_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_OwnedVehicles = InternalCompilerInterface.GetBufferLookup<OwnedVehicle>(ref this.__TypeHandle.__Game_Vehicles_OwnedVehicle_RO_BufferLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_CommuterHouseholds = InternalCompilerInterface.GetComponentLookup<CommuterHousehold>(ref this.__TypeHandle.__Game_Citizens_CommuterHousehold_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_HouseholdArchetype = this.m_HouseholdArchetype;
			JobHandle jobHandle2;
			citizenAITickJob.m_OutsideConnectionEntities = this.m_OutsideConnectionQuery.ToEntityListAsync(Allocator.TempJob, out jobHandle2);
			citizenAITickJob.m_EconomyParameters = this.m_EconomyParameterQuery.GetSingleton<EconomyParameterData>();
			citizenAITickJob.m_LeisureParameters = this.m_LeisureParameterQuery.GetSingleton<LeisureParametersData>();
			citizenAITickJob.m_LeisureConfig = this.__query_963917315_1.GetSingleton<LeisureConfigData>();
			citizenAITickJob.m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter();
			citizenAITickJob.m_SimulationFrame = this.m_SimulationSystem.frameIndex;
			citizenAITickJob.m_NormalizedTime = this.m_TimeSystem.normalizedTime;
			citizenAITickJob.m_TimeData = this.m_TimeDataQuery.GetSingleton<TimeData>();
			citizenAITickJob.m_PopulationEntity = this.m_PopulationQuery.GetSingletonEntity();
			citizenAITickJob.m_CarReserverQueue = this.m_ParallelCarReserveQueue;
			citizenAITickJob.m_MailSenderQueue = nativeQueue.AsParallelWriter();
			citizenAITickJob.m_SleepQueue = nativeQueue2.AsParallelWriter();
			JobHandle jobHandle3;
			citizenAITickJob.m_AreaVisitorEventQueue = this.m_AreaVisitorEventSystem.GetEventWriter(out jobHandle3);
			JobHandle jobHandle4;
			citizenAITickJob.m_VisitorLeftQueue = this.m_LocationVisitorSystem.GetEventWriter(out jobHandle4);
			citizenAITickJob.m_CurrentVisits = InternalCompilerInterface.GetComponentLookup<CurrentVisit>(ref this.__TypeHandle.__Game_Citizens_CurrentVisit_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_LeisureStates = InternalCompilerInterface.GetComponentLookup<LeisureState>(ref this.__TypeHandle.__Game_Citizens_LeisureState_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenAITickJob.m_RandomSeed = RandomSeed.Next();
			citizenAITickJob.m_LeisureDecisionCounterQueue = parallelWriter;
			citizenAITickJob.m_LeisureDecisionCounterOn = this.m_LeisureDecisionCounter.IsEnabled;
			citizenAITickJob.m_SeekQueue = this.m_SeekQueue.AsParallelWriter();
			citizenAITickJob.m_SmallCityJobs = SmallCity<SCJob>.Create(ref base.CheckedStateRef, citizenAITickJob.m_CommandBuffer);
			citizenAITickJob.m_SmallCityLeisure = SmallCity<SCLeisure>.Create(ref base.CheckedStateRef, citizenAITickJob.m_CommandBuffer);
			citizenAITickJob.m_SmallCityShopping = SmallCity<SCShopping>.Create(ref base.CheckedStateRef, citizenAITickJob.m_CommandBuffer);
            citizenAITickJob.m_SmallCitySleep = SmallCity<SCSleep>.Create(ref base.CheckedStateRef);
            CitizenBehaviorSystem.CitizenAITickJob citizenAITickJob2 = citizenAITickJob;
			JobHandle jobHandle5 = citizenAITickJob2.ScheduleParallelByRef(this.m_CitizenQuery, JobHandle.CombineDependencies(JobUtils.CombineDependencies(this.m_CarReserveWriters, base.Dependency, jobHandle2, jobHandle3, jobHandle4), jobHandle, this.m_SeekDeps));
			SmallCity<SCLeisure>.AddProducer(ref base.CheckedStateRef, jobHandle5);
			citizenAITickJob2.m_OutsideConnectionEntities.Dispose(jobHandle5);
			this.m_EndFrameBarrier.AddJobHandleForProducer(jobHandle5);
			if (this.m_LeisureDecisionCounter.IsEnabled)
			{
				this.m_LeisureDecisionCounter.AddWriter(jobHandle5);
			}
			if (nativeQueue3.IsCreated)
			{
				nativeQueue3.Dispose(jobHandle5);
			}
			this.AddCarReserveWriter(jobHandle5);
			this.m_AreaVisitorEventSystem.AddJobHandleForProducer(jobHandle5);
			this.m_LocationVisitorSystem.AddJobHandleForProducer(jobHandle5);
			CitizenBehaviorSystem.CountSeeksJob countSeeksJob = default(CitizenBehaviorSystem.CountSeeksJob);
			countSeeksJob.m_SeekQueue = this.m_SeekQueue;
			countSeeksJob.m_SeekCounts = this.m_SeekCounts;
			this.m_SeekDeps = countSeeksJob.Schedule(jobHandle5);
			CitizenBehaviorSystem.CitizenReserveHouseholdCarJob citizenReserveHouseholdCarJob = default(CitizenBehaviorSystem.CitizenReserveHouseholdCarJob);
			citizenReserveHouseholdCarJob.m_CarKeepers = InternalCompilerInterface.GetComponentLookup<CarKeeper>(ref this.__TypeHandle.__Game_Citizens_CarKeeper_RW_ComponentLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_HouseholdMembers = InternalCompilerInterface.GetComponentLookup<HouseholdMember>(ref this.__TypeHandle.__Game_Citizens_HouseholdMember_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_PropertyRenters = InternalCompilerInterface.GetComponentLookup<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_OwnedVehicles = InternalCompilerInterface.GetBufferLookup<OwnedVehicle>(ref this.__TypeHandle.__Game_Vehicles_OwnedVehicle_RO_BufferLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_DistrictModifiers = InternalCompilerInterface.GetBufferLookup<DistrictModifier>(ref this.__TypeHandle.__Game_Areas_DistrictModifier_RO_BufferLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_CurrentDistricts = InternalCompilerInterface.GetComponentLookup<CurrentDistrict>(ref this.__TypeHandle.__Game_Areas_CurrentDistrict_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_CurrentOverlayDistricts = InternalCompilerInterface.GetComponentLookup<CurrentOverlayDistrict>(ref this.__TypeHandle.__Game_Areas_CurrentOverlayDistrict_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_PersonalCars = InternalCompilerInterface.GetComponentLookup<Game.Vehicles.PersonalCar>(ref this.__TypeHandle.__Game_Vehicles_PersonalCar_RW_ComponentLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_Citizens = InternalCompilerInterface.GetComponentLookup<Citizen>(ref this.__TypeHandle.__Game_Citizens_Citizen_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_BicycleOwners = InternalCompilerInterface.GetComponentLookup<BicycleOwner>(ref this.__TypeHandle.__Game_Citizens_BicycleOwner_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenReserveHouseholdCarJob.m_ReserverQueue = this.m_CarReserveQueue;
			JobHandle jobHandle6 = citizenReserveHouseholdCarJob.Schedule(JobHandle.CombineDependencies(jobHandle5, this.m_CarReserveWriters));
			this.m_EndFrameBarrier.AddJobHandleForProducer(jobHandle6);
			this.AddCarReserveWriter(jobHandle6);
			CitizenBehaviorSystem.CitizenTryCollectMailJob citizenTryCollectMailJob = default(CitizenBehaviorSystem.CitizenTryCollectMailJob);
			citizenTryCollectMailJob.m_CurrentBuildingData = InternalCompilerInterface.GetComponentLookup<CurrentBuilding>(ref this.__TypeHandle.__Game_Citizens_CurrentBuilding_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenTryCollectMailJob.m_PrefabRefData = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenTryCollectMailJob.m_SpawnableBuildingData = InternalCompilerInterface.GetComponentLookup<SpawnableBuildingData>(ref this.__TypeHandle.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenTryCollectMailJob.m_MailAccumulationData = InternalCompilerInterface.GetComponentLookup<MailAccumulationData>(ref this.__TypeHandle.__Game_Prefabs_MailAccumulationData_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenTryCollectMailJob.m_ServiceObjectData = InternalCompilerInterface.GetComponentLookup<ServiceObjectData>(ref this.__TypeHandle.__Game_Prefabs_ServiceObjectData_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizenTryCollectMailJob.m_MailSenderData = InternalCompilerInterface.GetComponentLookup<MailSender>(ref this.__TypeHandle.__Game_Citizens_MailSender_RW_ComponentLookup,ref  base.CheckedStateRef);
			citizenTryCollectMailJob.m_MailProducerData = InternalCompilerInterface.GetComponentLookup<MailProducer>(ref this.__TypeHandle.__Game_Buildings_MailProducer_RW_ComponentLookup,ref  base.CheckedStateRef);
			citizenTryCollectMailJob.m_MailSenderQueue = nativeQueue;
			JobHandle jobHandle7 = citizenTryCollectMailJob.Schedule(jobHandle5);
			this.m_EndFrameBarrier.AddJobHandleForProducer(jobHandle7);
			nativeQueue.Dispose(jobHandle7);
			CitizenBehaviorSystem.CitizeSleepJob citizeSleepJob = default(CitizenBehaviorSystem.CitizeSleepJob);
			citizeSleepJob.m_CurrentBuildingData = InternalCompilerInterface.GetComponentLookup<CurrentBuilding>(ref this.__TypeHandle.__Game_Citizens_CurrentBuilding_RO_ComponentLookup,ref  base.CheckedStateRef);
			citizeSleepJob.m_CitizenPresenceData = InternalCompilerInterface.GetComponentLookup<CitizenPresence>(ref this.__TypeHandle.__Game_Buildings_CitizenPresence_RW_ComponentLookup,ref  base.CheckedStateRef);
			citizeSleepJob.m_SleepQueue = nativeQueue2;
			JobHandle jobHandle8 = citizeSleepJob.Schedule(jobHandle5);
			nativeQueue2.Dispose(jobHandle8);
			base.Dependency = JobHandle.CombineDependencies(jobHandle6, jobHandle7, jobHandle8);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void __AssignQueries(ref SystemState state)
		{
			EntityQueryBuilder entityQueryBuilder = new EntityQueryBuilder(Allocator.Temp);
			this.__query_963917315_0 = entityQueryBuilder.WithAll<ParkingParametersData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			this.__query_963917315_1 = entityQueryBuilder.WithAll<LeisureConfigData>().WithOptions(EntityQueryOptions.IncludeSystems).Build(ref state);
			entityQueryBuilder.Reset();
			entityQueryBuilder.Dispose();
		}

		protected override void OnCreateForCompiler()
		{
			base.OnCreateForCompiler();
			this.__AssignQueries(ref  base.CheckedStateRef);
			this.__TypeHandle.__AssignHandles(ref  base.CheckedStateRef);
		}

		[Preserve]
		public CitizenBehaviorSystem()
		{
		}

		public static readonly float kMaxPathfindCost = 17000f;

		public static readonly int kMinLeisurePossibility = 80;

		public static readonly uint kLeisureSeekerCooldownFrames = 20000U;

		private JobHandle m_CarReserveWriters;

		private EntityQuery m_CitizenQuery;

		private EntityQuery m_OutsideConnectionQuery;

		private EntityQuery m_EconomyParameterQuery;

		private EntityQuery m_LeisureParameterQuery;

		private EntityQuery m_TimeDataQuery;

		private EntityQuery m_PopulationQuery;

		private SimulationSystem m_SimulationSystem;

		private TimeSystem m_TimeSystem;

		private EndFrameBarrier m_EndFrameBarrier;

		private EntityArchetype m_HouseholdArchetype;

		private AreaVisitorEventSystem m_AreaVisitorEventSystem;

		private LocationVisitorSystem m_LocationVisitorSystem;

		private NativeQueue<Entity> m_CarReserveQueue;

		private NativeQueue<Entity>.ParallelWriter m_ParallelCarReserveQueue;

		[DebugWatchValue]
		private DebugWatchDistribution m_LeisureDecisionCounter;

		private NativeQueue<int> m_SeekQueue;

		private NativeArray<int> m_SeekCounts;

		private JobHandle m_SeekDeps;

		private CitizenBehaviorSystem.TypeHandle __TypeHandle;

		private EntityQuery __query_963917315_0;

		private EntityQuery __query_963917315_1;

		[BurstCompile]
		private struct CountSeeksJob : IJob
		{
			public void Execute()
			{
				int num;
				while (this.m_SeekQueue.TryDequeue(out num))
				{
					int num2 = num;
					int num3 = this.m_SeekCounts[num2];
					this.m_SeekCounts[num2] = num3 + 1;
				}
			}

			public NativeQueue<int> m_SeekQueue;

			public NativeArray<int> m_SeekCounts;
		}

		[BurstCompile]
		private struct CitizenReserveHouseholdCarJob : IJob
		{
			public void Execute()
			{
				Entity entity;
				while (this.m_ReserverQueue.TryDequeue(out entity))
				{
					Citizen citizen;
					HouseholdMember householdMember;
					BicycleOwner bicycleOwner;
					Game.Vehicles.PersonalCar personalCar;
					if (this.m_Citizens.TryGetComponent(entity, out citizen) && citizen.GetAge() != CitizenAge.Child && !this.m_CarKeepers.IsComponentEnabled(entity) && this.m_HouseholdMembers.TryGetComponent(entity, out householdMember) && (!this.m_BicycleOwners.TryGetEnabledComponent(entity, out bicycleOwner) || !this.m_PersonalCars.TryGetComponent(bicycleOwner.m_Bicycle, out personalCar) || (personalCar.m_State & PersonalCarFlags.HomeTarget) != (PersonalCarFlags)0U))
					{
						float num = 100f;
						PropertyRenter propertyRenter;
						CurrentDistrict currentDistrict;
						if (this.m_PropertyRenters.TryGetComponent(householdMember.m_Household, out propertyRenter) && this.m_CurrentDistricts.TryGetComponent(propertyRenter.m_Property, out currentDistrict))
						{
							CurrentOverlayDistrict currentOverlayDistrict = (this.m_CurrentOverlayDistricts.HasComponent(propertyRenter.m_Property) ? this.m_CurrentOverlayDistricts[propertyRenter.m_Property] : default(CurrentOverlayDistrict));
							AreaUtils.ApplyModifier(ref num, currentDistrict, currentOverlayDistrict, this.m_DistrictModifiers, DistrictModifierType.CarReserveProbability);
						}
						if (citizen.GetPseudoRandom(CitizenPseudoRandom.CarProbability).NextFloat(100f) <= num)
						{
							Entity @null = Entity.Null;
							if (HouseholdBehaviorSystem.GetFreeCar(householdMember.m_Household, this.m_OwnedVehicles, this.m_PersonalCars, ref @null))
							{
								this.m_CarKeepers.SetComponentEnabled(entity, true);
								this.m_CarKeepers[entity] = new CarKeeper
								{
									m_Car = @null
								};
								Game.Vehicles.PersonalCar personalCar2 = this.m_PersonalCars[@null];
								personalCar2.m_Keeper = entity;
								this.m_PersonalCars[@null] = personalCar2;
							}
						}
					}
				}
			}

			public ComponentLookup<CarKeeper> m_CarKeepers;

			public ComponentLookup<Game.Vehicles.PersonalCar> m_PersonalCars;

			[ReadOnly]
			public ComponentLookup<HouseholdMember> m_HouseholdMembers;

			[ReadOnly]
			public ComponentLookup<PropertyRenter> m_PropertyRenters;

			[ReadOnly]
			public BufferLookup<OwnedVehicle> m_OwnedVehicles;

			[ReadOnly]
			public BufferLookup<DistrictModifier> m_DistrictModifiers;

			[ReadOnly]
			public ComponentLookup<CurrentDistrict> m_CurrentDistricts;

			[ReadOnly]
			public ComponentLookup<CurrentOverlayDistrict> m_CurrentOverlayDistricts;

			[ReadOnly]
			public ComponentLookup<Citizen> m_Citizens;

			[ReadOnly]
			public ComponentLookup<BicycleOwner> m_BicycleOwners;

			public NativeQueue<Entity> m_ReserverQueue;
		}

		[BurstCompile]
		private struct CitizenTryCollectMailJob : IJob
		{
			public void Execute()
			{
				Entity entity;
				while (this.m_MailSenderQueue.TryDequeue(out entity))
				{
					CurrentBuilding currentBuilding;
					MailProducer mailProducer;
					if (this.m_CurrentBuildingData.TryGetComponent(entity, out currentBuilding) && this.m_MailProducerData.TryGetComponent(currentBuilding.m_CurrentBuilding, out mailProducer) && mailProducer.m_SendingMail >= 15 && !this.RequireCollect(this.m_PrefabRefData[currentBuilding.m_CurrentBuilding].m_Prefab))
					{
						bool flag = this.m_MailSenderData.IsComponentEnabled(entity);
						MailSender mailSender = (flag ? this.m_MailSenderData[entity] : default(MailSender));
						int num = math.min((int)mailProducer.m_SendingMail, (int)(100 - mailSender.m_Amount));
						if (num > 0)
						{
							mailSender.m_Amount = (ushort)((int)mailSender.m_Amount + num);
							mailProducer.m_SendingMail = (ushort)((int)mailProducer.m_SendingMail - num);
							this.m_MailProducerData[currentBuilding.m_CurrentBuilding] = mailProducer;
							if (!flag)
							{
								this.m_MailSenderData.SetComponentEnabled(entity, true);
							}
							this.m_MailSenderData[entity] = mailSender;
						}
					}
				}
			}

			private bool RequireCollect(Entity prefab)
			{
				if (this.m_SpawnableBuildingData.HasComponent(prefab))
				{
					SpawnableBuildingData spawnableBuildingData = this.m_SpawnableBuildingData[prefab];
					if (this.m_MailAccumulationData.HasComponent(spawnableBuildingData.m_ZonePrefab))
					{
						return this.m_MailAccumulationData[spawnableBuildingData.m_ZonePrefab].m_RequireCollect;
					}
				}
				else if (this.m_ServiceObjectData.HasComponent(prefab))
				{
					ServiceObjectData serviceObjectData = this.m_ServiceObjectData[prefab];
					if (this.m_MailAccumulationData.HasComponent(serviceObjectData.m_Service))
					{
						return this.m_MailAccumulationData[serviceObjectData.m_Service].m_RequireCollect;
					}
				}
				return false;
			}

			[ReadOnly]
			public ComponentLookup<CurrentBuilding> m_CurrentBuildingData;

			[ReadOnly]
			public ComponentLookup<PrefabRef> m_PrefabRefData;

			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> m_SpawnableBuildingData;

			[ReadOnly]
			public ComponentLookup<MailAccumulationData> m_MailAccumulationData;

			[ReadOnly]
			public ComponentLookup<ServiceObjectData> m_ServiceObjectData;

			public ComponentLookup<MailSender> m_MailSenderData;

			public ComponentLookup<MailProducer> m_MailProducerData;

			public NativeQueue<Entity> m_MailSenderQueue;
		}

		[BurstCompile]
		private struct CitizeSleepJob : IJob
		{
			public void Execute()
			{
				Entity entity;
				while (this.m_SleepQueue.TryDequeue(out entity))
				{
					if (this.m_CurrentBuildingData.HasComponent(entity))
					{
						CurrentBuilding currentBuilding = this.m_CurrentBuildingData[entity];
						if (this.m_CitizenPresenceData.HasComponent(currentBuilding.m_CurrentBuilding))
						{
							CitizenPresence citizenPresence = this.m_CitizenPresenceData[currentBuilding.m_CurrentBuilding];
							citizenPresence.m_Delta = (sbyte)math.max(-127, (int)(citizenPresence.m_Delta - 1));
							this.m_CitizenPresenceData[currentBuilding.m_CurrentBuilding] = citizenPresence;
						}
					}
				}
			}

			[ReadOnly]
			public ComponentLookup<CurrentBuilding> m_CurrentBuildingData;

			public ComponentLookup<CitizenPresence> m_CitizenPresenceData;

			public NativeQueue<Entity> m_SleepQueue;
		}

		[BurstCompile]
		private struct CitizenAITickJob : IJobChunk
		{
            public SmallCity<SCSleep> m_SmallCitySleep;
            private bool CheckSleep(int index, Entity entity, ref Citizen citizen, Entity currentBuilding, Entity home, DynamicBuffer<TripNeeded> trips, ref EconomyParameterData economyParameters, bool isWorker, Worker worker, bool isStudent, Game.Citizens.Student student, bool isCarKeeper, Entity carEntity)
			{
				if (home != Entity.Null && CitizenBehaviorSystem.IsSleepTime(entity, citizen, ref economyParameters, this.m_NormalizedTime, isWorker, worker, isStudent, student))
				{
					if (currentBuilding == home)
					{
						if (this.m_CurrentVisits.HasComponent(entity) && this.m_CurrentVisits.IsComponentEnabled(entity))
						{
							this.m_VisitorLeftQueue.Enqueue(new VisitorLeftEvent
							{
								m_Citizen = entity,
								m_Building = currentBuilding
							});
						}
						this.m_CommandBuffer.AddComponent<TravelPurpose>(index, entity, new TravelPurpose
						{
							m_Purpose = Game.Citizens.Purpose.Sleeping
						});
						this.m_SleepQueue.Enqueue(entity);
                        m_SmallCitySleep.Get().PrintGoingToSleep(entity);
                        this.ReleaseCar(index, entity, isCarKeeper, carEntity, home);
					}
					else
					{
						this.GoHome(entity, home, trips, currentBuilding, isCarKeeper);
					}
					return true;
				}
				return false;
			}

			private void GoHome(Entity entity, Entity target, DynamicBuffer<TripNeeded> trips, Entity currentBuilding, bool isCarKeeper)
			{
				if (target == Entity.Null)
				{
					return;
				}
				if (currentBuilding == target)
				{
					return;
				}
				if (!isCarKeeper)
				{
					this.m_CarReserverQueue.Enqueue(entity);
				}
				this.m_MailSenderQueue.Enqueue(entity);
				TripNeeded tripNeeded = new TripNeeded
				{
					m_TargetAgent = target,
					m_Purpose = Game.Citizens.Purpose.GoingHome,
					m_Priority = 128
				};
				trips.Add(tripNeeded);
			}

			private void GoToOutsideConnection(Entity entity, Entity household, Entity currentBuilding, Entity targetBuilding, ref Citizen citizen, DynamicBuffer<TripNeeded> trips, Game.Citizens.Purpose purpose, ref Unity.Mathematics.Random random, bool isCarKeeper)
			{
				if (purpose == Game.Citizens.Purpose.MovingAway)
				{
					for (int i = 0; i < trips.Length; i++)
					{
						if (trips[i].m_Purpose == Game.Citizens.Purpose.MovingAway)
						{
							return;
						}
					}
				}
				if (!this.m_OutsideConnections.HasComponent(currentBuilding))
				{
					if (!isCarKeeper)
					{
						this.m_CarReserverQueue.Enqueue(entity);
					}
					this.m_MailSenderQueue.Enqueue(entity);
					if (targetBuilding == Entity.Null)
					{
						OutsideConnectionTransferType outsideConnectionTransferType = OutsideConnectionTransferType.Train | OutsideConnectionTransferType.Air | OutsideConnectionTransferType.Ship;
						if (this.m_OwnedVehicles.HasBuffer(household) && this.m_OwnedVehicles[household].Length > 0)
						{
							outsideConnectionTransferType |= OutsideConnectionTransferType.Road;
						}
						BuildingUtils.GetRandomOutsideConnectionByTransferType(ref this.m_OutsideConnectionEntities, ref this.m_OutsideConnectionDatas, ref this.m_Prefabs, random, outsideConnectionTransferType, out targetBuilding);
					}
					if (targetBuilding == Entity.Null && this.m_OutsideConnectionEntities.Length != 0)
					{
						int num = random.NextInt(this.m_OutsideConnectionEntities.Length);
						targetBuilding = this.m_OutsideConnectionEntities[num];
					}
					trips.Add(new TripNeeded
					{
						m_TargetAgent = targetBuilding,
						m_Purpose = purpose,
						m_Priority = 128
					});
					return;
				}
				if (purpose == Game.Citizens.Purpose.MovingAway)
				{
					citizen.m_State |= CitizenFlags.MovingAwayReachOC;
				}
			}

			private void GoShopping(int chunkIndex, Entity citizen, bool isCarKeeper, Entity household, HouseholdNeed need, float3 position)
			{
				if (!isCarKeeper)
				{
					this.m_CarReserverQueue.Enqueue(citizen);
				}
				this.m_MailSenderQueue.Enqueue(citizen);
				this.m_CommandBuffer.AddComponent<ResourceBuyer>(chunkIndex, citizen, new ResourceBuyer
				{
					m_Payer = household,
					m_Flags = SetupTargetFlags.Commercial,
					m_Location = position,
					m_ResourceNeeded = need.m_Resource,
					m_AmountNeeded = need.m_Amount
				});
			}

			private float GetTimeLeftUntilInterval(float2 interval)
			{
				if (this.m_NormalizedTime >= interval.x)
				{
					return 1f - this.m_NormalizedTime + interval.x;
				}
				return interval.x - this.m_NormalizedTime;
			}

			private bool DoLeisure(int chunkIndex, int citizenIndex, Entity citizenEntity, Entity householdEntity, Entity currentBuilding, Entity homeEntity, bool isTourist, ref Citizen citizenData, int population, ref Unity.Mathematics.Random random, ref EconomyParameterData economyParameters, bool isWorker, Worker worker, bool isStudent, Game.Citizens.Student student, ref NativeArray<LeisureSeekerCooldown> leisureSeekerCooldown)
			{
				bool useSCJ = m_SmallCityLeisure.Get().UsesNormalLeisure(citizenEntity);
				if (useSCJ && !m_SmallCityLeisure.Get().DoLeisure(citizenEntity, this.m_SimulationFrame)) {
					return false;
				}

				bool flag = homeEntity == Entity.Null && CitizenUtils.HasMovedIn(householdEntity, this.m_Households);
				if (isTourist)
				{
					if (this.m_OutsideConnections.HasComponent(currentBuilding) && this.m_TouristHouseholds[householdEntity].m_Hotel != Entity.Null)
					{
						return false;
					}
				}
				else if (!flag)
				{
					if (!useSCJ && this.m_SimulationFrame < leisureSeekerCooldown[citizenIndex].m_EndFrame)
					{
						return false;
					}
					int leisureCounter = citizenData.GetLeisureCounter();
					int num = this.m_LeisureConfig.m_LeisureWellbeingThreshold - citizenData.GetLeisureWellbeing();
					if (this.m_OutsideConnections.HasComponent(currentBuilding) || (!useSCJ && (leisureCounter > this.m_LeisureConfig.m_LeisureCounterSeekThreshold || num <= 0)))
					{
						return false;
					}
					if (!useSCJ && random.NextInt(this.m_LeisureParameters.m_LeisureRandomFactor) > num)
					{
						leisureSeekerCooldown[citizenIndex] = new LeisureSeekerCooldown
						{
							m_EndFrame = this.m_SimulationFrame + CitizenBehaviorSystem.kLeisureSeekerCooldownFrames
						};
						return false;
					}
					this.m_SeekQueue.Enqueue(CitizenBehaviorSystem.GetSeekIndex(citizenData.GetLeisureQuality(), leisureCounter));
				}
				int num2 = math.min(CitizenBehaviorSystem.kMinLeisurePossibility, Mathf.RoundToInt(200f / math.max(1f, math.sqrt(economyParameters.m_TrafficReduction * (float)population))));
				if (!isTourist && !flag && !useSCJ && random.NextInt(100) > num2)
				{
					citizenData.SetLeisureCounter(15);
					return true;
				}
				float2 sleepTime = CitizenBehaviorSystem.GetSleepTime(citizenEntity, citizenData, ref economyParameters, isWorker, worker, isStudent, student);
				float num4;
				float num3 = (num4 = this.GetTimeLeftUntilInterval(sleepTime));
				if (isWorker)
				{
					citizenData.m_UnemploymentTimeCounter = 0f;
					float2 timeToWork = WorkerSystem.GetTimeToWork(citizenData, worker, ref economyParameters, true);
					num4 = math.min(num4, this.GetTimeLeftUntilInterval(timeToWork));
				}
				else if (isStudent)
				{
					citizenData.m_UnemploymentTimeCounter = 0f;
					float2 timeToStudy = StudentSystem.GetTimeToStudy(citizenData, student, ref economyParameters);
					num4 = math.min(num4, this.GetTimeLeftUntilInterval(timeToStudy));
				}
				if (isTourist)
				{
					citizenData.SetLeisureCounter(0);
				}
				uint num5 = (uint)(num4 * 262144f);
				uint num6 = (uint)(num3 * 262144f);
				Leisure leisure = new Leisure
				{
					m_LastPossibleFrame = this.m_SimulationFrame + num5,
					m_LastPossibleFrameSkippingWork = this.m_SimulationFrame + num6
				};
				if (this.m_LeisureDecisionCounterOn && !isTourist)
				{
					this.m_LeisureDecisionCounterQueue.Enqueue(citizenData.GetLeisureCounter());
				}
				this.m_CommandBuffer.AddComponent<Leisure>(chunkIndex, citizenEntity, leisure);
				return true;
			}

			private void ReleaseCar(int chunkIndex, Entity citizen, bool isCarKeeper, Entity car, Entity home)
			{
				if (isCarKeeper)
				{
					if (this.m_PersonalCars.HasComponent(car))
					{
						Game.Vehicles.PersonalCar personalCar = this.m_PersonalCars[car];
						personalCar.m_Keeper = Entity.Null;
						this.m_PersonalCars[car] = personalCar;
						Game.Objects.Transform transform;
						Game.Objects.Transform transform2;
						if (home != Entity.Null && (personalCar.m_State & PersonalCarFlags.HomeTarget) == (PersonalCarFlags)0U && this.m_ParkedCarData.HasComponent(car) && this.m_Transforms.TryGetComponent(car, out transform) && this.m_Transforms.TryGetComponent(home, out transform2) && math.distancesq(transform.m_Position, transform2.m_Position) > this.m_MaxParkingSearchDistance * this.m_MaxParkingSearchDistance)
						{
							this.m_CommandBuffer.AddComponent<FixParkingLocation>(chunkIndex, car, new FixParkingLocation(Entity.Null, home));
							this.m_CommandBuffer.AddComponent<Updated>(chunkIndex, car);
						}
					}
					this.m_CommandBuffer.SetComponentEnabled<CarKeeper>(chunkIndex, citizen, false);
				}
			}

			private bool AttendMeeting(int chunkIndex, Entity entity, ref Citizen citizen, AttendingMeeting attendingMeeting, bool isCarKeeper, Entity household, Entity currentBuilding, DynamicBuffer<TripNeeded> trips, ref Unity.Mathematics.Random random)
			{
				if (!isCarKeeper)
				{
					this.m_CarReserverQueue.Enqueue(entity);
				}
				Entity meeting = attendingMeeting.m_Meeting;
				if (this.m_Attendees.HasBuffer(meeting) && this.m_Meetings.HasComponent(meeting))
				{
					CoordinatedMeeting coordinatedMeeting = this.m_Meetings[meeting];
					if (coordinatedMeeting.m_Status != MeetingStatus.Done && this.m_Prefabs.HasComponent(meeting))
					{
						HaveCoordinatedMeetingData haveCoordinatedMeetingData = this.m_MeetingDatas[this.m_Prefabs[meeting].m_Prefab][coordinatedMeeting.m_Phase];
						DynamicBuffer<CoordinatedMeetingAttendee> dynamicBuffer = this.m_Attendees[meeting];
						if (coordinatedMeeting.m_Status == MeetingStatus.Waiting && coordinatedMeeting.m_Target == Entity.Null)
						{
							if (dynamicBuffer.Length > 0 && dynamicBuffer[0].m_Attendee == entity)
							{
								if (haveCoordinatedMeetingData.m_TravelPurpose.m_Purpose == Game.Citizens.Purpose.Shopping)
								{
									float3 position = this.m_Transforms[currentBuilding].m_Position;
									this.GoShopping(chunkIndex, entity, isCarKeeper, household, new HouseholdNeed
									{
										m_Resource = haveCoordinatedMeetingData.m_TravelPurpose.m_Resource,
										m_Amount = haveCoordinatedMeetingData.m_TravelPurpose.m_Data
									}, position);
									return true;
								}
								if (haveCoordinatedMeetingData.m_TravelPurpose.m_Purpose == Game.Citizens.Purpose.Traveling)
								{
									Citizen citizen2 = default(Citizen);
									this.GoToOutsideConnection(entity, household, currentBuilding, Entity.Null, ref citizen2, trips, haveCoordinatedMeetingData.m_TravelPurpose.m_Purpose, ref random, isCarKeeper);
								}
								else
								{
									if (haveCoordinatedMeetingData.m_TravelPurpose.m_Purpose != Game.Citizens.Purpose.GoingHome)
									{
										trips.Add(new TripNeeded
										{
											m_Purpose = haveCoordinatedMeetingData.m_TravelPurpose.m_Purpose,
											m_Resource = haveCoordinatedMeetingData.m_TravelPurpose.m_Resource,
											m_Data = haveCoordinatedMeetingData.m_TravelPurpose.m_Data,
											m_TargetAgent = default(Entity),
											m_Priority = 128
										});
										return true;
									}
									Entity entity2 = Entity.Null;
									if (this.m_PropertyRenters.HasComponent(household))
									{
										entity2 = this.m_PropertyRenters[household].m_Property;
									}
									else if (this.m_HomelessHouseholds.HasComponent(household))
									{
										entity2 = this.m_HomelessHouseholds[household].m_TempHome;
									}
									if (entity2 != Entity.Null)
									{
										coordinatedMeeting.m_Target = entity2;
										this.m_Meetings[meeting] = coordinatedMeeting;
										this.GoHome(entity, entity2, trips, currentBuilding, isCarKeeper);
									}
									else
									{
										coordinatedMeeting.m_Status = MeetingStatus.Done;
										this.m_Meetings[meeting] = coordinatedMeeting;
									}
								}
							}
						}
						else if (coordinatedMeeting.m_Status == MeetingStatus.Waiting || coordinatedMeeting.m_Status == MeetingStatus.Traveling)
						{
							for (int i = 0; i < dynamicBuffer.Length; i++)
							{
								if (dynamicBuffer[i].m_Attendee == entity)
								{
									if (coordinatedMeeting.m_Target != Entity.Null && currentBuilding != coordinatedMeeting.m_Target && (!this.m_PropertyRenters.HasComponent(coordinatedMeeting.m_Target) || this.m_PropertyRenters[coordinatedMeeting.m_Target].m_Property != currentBuilding))
									{
										trips.Add(new TripNeeded
										{
											m_Purpose = haveCoordinatedMeetingData.m_TravelPurpose.m_Purpose,
											m_Resource = haveCoordinatedMeetingData.m_TravelPurpose.m_Resource,
											m_Data = haveCoordinatedMeetingData.m_TravelPurpose.m_Data,
											m_TargetAgent = coordinatedMeeting.m_Target,
											m_Priority = 128
										});
									}
									return true;
								}
							}
							this.m_CommandBuffer.RemoveComponent<AttendingMeeting>(chunkIndex, entity);
							return false;
						}
					}
					return coordinatedMeeting.m_Status != MeetingStatus.Done;
				}
				this.m_CommandBuffer.RemoveComponent<AttendingMeeting>(chunkIndex, entity);
				return false;
			}

			public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				m_SmallCityLeisure.SetCommandBuffer(m_CommandBuffer, unfilteredChunkIndex);
				m_SmallCityShopping.SetCommandBuffer(m_CommandBuffer, unfilteredChunkIndex);
				Unity.Mathematics.Random random = this.m_RandomSeed.GetRandom(unfilteredChunkIndex);
				NativeArray<Entity> nativeArray = chunk.GetNativeArray(this.m_EntityType);
				NativeArray<Citizen> nativeArray2 = chunk.GetNativeArray<Citizen>(ref this.m_CitizenType);
				NativeArray<HouseholdMember> nativeArray3 = chunk.GetNativeArray<HouseholdMember>(ref this.m_HouseholdMemberType);
				NativeArray<CurrentBuilding> nativeArray4 = chunk.GetNativeArray<CurrentBuilding>(ref this.m_CurrentBuildingType);
				NativeArray<HealthProblem> nativeArray5 = chunk.GetNativeArray<HealthProblem>(ref this.m_HealthProblemType);
				BufferAccessor<TripNeeded> bufferAccessor = chunk.GetBufferAccessor<TripNeeded>(ref this.m_TripType);
				NativeArray<Leisure> nativeArray6 = chunk.GetNativeArray<Leisure>(ref this.m_LeisureType);
				NativeArray<Criminal> nativeArray7 = chunk.GetNativeArray<Criminal>(ref this.m_CriminalType);
				NativeArray<Worker> nativeArray8 = chunk.GetNativeArray<Worker>(ref this.m_WorkerType);
				NativeArray<Game.Citizens.Student> nativeArray9 = chunk.GetNativeArray<Game.Citizens.Student>(ref this.m_StudentType);
				NativeArray<AttendingMeeting> nativeArray10 = chunk.GetNativeArray<AttendingMeeting>(ref this.m_AttendingMeetingType);
				NativeArray<LeisureSeekerCooldown> nativeArray11 = chunk.GetNativeArray<LeisureSeekerCooldown>(ref this.m_LeisureSeekerCooldownType);
				NativeArray<AreaVisitor> nativeArray12 = chunk.GetNativeArray<AreaVisitor>(ref this.m_AreaVisitorType);
				NativeArray<CarKeeper> nativeArray13 = chunk.GetNativeArray<CarKeeper>(ref this.m_CarKeeperType);
				EnabledMask enabledMask = chunk.GetEnabledMask<CarKeeper>(ref this.m_CarKeeperType);
				int population = this.m_PopulationData[this.m_PopulationEntity].m_Population;
				bool flag = chunk.Has<HealthProblem>(ref this.m_HealthProblemType);
				bool flag2 = chunk.Has<Leisure>(ref this.m_LeisureType);
				bool flag3 = chunk.Has<Worker>(ref this.m_WorkerType);
				bool flag4 = chunk.Has<Game.Citizens.Student>(ref this.m_StudentType);
				bool flag5 = chunk.Has<CarKeeper>(ref this.m_CarKeeperType);
				for (int i = 0; i < nativeArray.Length; i++)
				{
					Citizen citizen = nativeArray2[i];
					if (!flag || !CitizenUtils.IsDead(nativeArray5[i]))
					{
						Entity entity = nativeArray3[i].m_Household;
						Entity entity2 = nativeArray[i];
						bool flag6 = (citizen.m_State & CitizenFlags.Tourist) > CitizenFlags.None;
						Criminal criminal;
						if (!CollectionUtils.TryGet<Criminal>(nativeArray7, i, out criminal) || (criminal.m_Flags & (CriminalFlags.Prisoner | CriminalFlags.Arrested | CriminalFlags.Sentenced)) == (CriminalFlags)0)
						{
							DynamicBuffer<TripNeeded> dynamicBuffer = bufferAccessor[i];
							if (entity == Entity.Null)
							{
								entity = this.m_CommandBuffer.CreateEntity(unfilteredChunkIndex, this.m_HouseholdArchetype);
								this.m_CommandBuffer.SetComponent<HouseholdMember>(unfilteredChunkIndex, entity2, new HouseholdMember
								{
									m_Household = entity
								});
								this.m_CommandBuffer.SetBuffer<HouseholdCitizen>(unfilteredChunkIndex, entity).Add(new HouseholdCitizen
								{
									m_Citizen = entity2
								});
								global::UnityEngine.Debug.LogWarning(string.Format("Citizen:{0} don't have valid household", entity2.Index));
							}
							else if (!this.m_Households.HasComponent(entity))
							{
								this.m_CommandBuffer.AddComponent<Deleted>(unfilteredChunkIndex, entity2, default(Deleted));
							}
							else
							{
								Entity currentBuilding = nativeArray4[i].m_CurrentBuilding;
								if (currentBuilding == Entity.Null && this.m_MovingAway.HasComponent(entity))
								{
									this.m_CommandBuffer.AddComponent<Deleted>(unfilteredChunkIndex, entity, default(Deleted));
								}
								else if (this.m_Transforms.HasComponent(currentBuilding) && (!this.m_InDangerData.HasComponent(currentBuilding) || (this.m_InDangerData[currentBuilding].m_Flags & DangerFlags.StayIndoors) == (DangerFlags)0U))
								{
									bool flag7 = (citizen.m_State & CitizenFlags.Commuter) > CitizenFlags.None;
									CitizenAge age = citizen.GetAge();
									if (flag7 && (age == CitizenAge.Elderly || age == CitizenAge.Child))
									{
										this.m_CommandBuffer.AddComponent<Deleted>(unfilteredChunkIndex, entity2, default(Deleted));
									}
									bool flag8 = flag5 && enabledMask[i];
									MovingAway movingAway;
									if ((citizen.m_State & CitizenFlags.MovingAwayReachOC) != CitizenFlags.None)
									{
										this.m_CommandBuffer.AddComponent<Deleted>(unfilteredChunkIndex, entity2, default(Deleted));
									}
									else if (this.m_MovingAway.TryGetComponent(entity, out movingAway))
									{
										this.GoToOutsideConnection(entity2, entity, currentBuilding, movingAway.m_Target, ref citizen, dynamicBuffer, Game.Citizens.Purpose.MovingAway, ref random, flag8);
										if (flag2)
										{
											AreaVisitorEvent areaVisitorEvent = new AreaVisitorEvent
											{
												m_Citizen = entity2,
												m_Provider = nativeArray6[i].m_TargetAgent,
												m_Action = AreaVisitorActionType.Leave,
												m_Reason = AreaVisitorEventReason.LeaveCity,
												m_Source = AreaVisitorEventSource.Leisure,
												m_LastPossibleFrameAtLeave = nativeArray6[i].m_LastPossibleFrame
											};
											this.m_AreaVisitorEventQueue.Enqueue(areaVisitorEvent);
											this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity2);
										}
										if (flag3)
										{
											this.m_CommandBuffer.RemoveComponent<Worker>(unfilteredChunkIndex, entity2);
										}
										if (flag4)
										{
											Entity school = nativeArray9[i].m_School;
											if (this.m_BuildingStudents.HasBuffer(school))
											{
												this.m_CommandBuffer.AddComponent<StudentsRemoved>(unfilteredChunkIndex, school);
											}
											this.m_CommandBuffer.RemoveComponent<Game.Citizens.Student>(unfilteredChunkIndex, entity2);
										}
										nativeArray2[i] = citizen;
									}
									else
									{
										Entity entity3 = Entity.Null;
										if (this.m_PropertyRenters.HasComponent(entity))
										{
											entity3 = this.m_PropertyRenters[entity].m_Property;
										}
										else if (flag6)
										{
											Entity hotel = this.m_TouristHouseholds[entity].m_Hotel;
											if (this.m_PropertyRenters.HasComponent(hotel))
											{
												entity3 = this.m_PropertyRenters[hotel].m_Property;
											}
										}
										else if (flag7)
										{
											if (this.m_OutsideConnections.HasComponent(currentBuilding))
											{
												entity3 = currentBuilding;
											}
											else
											{
												CommuterHousehold commuterHousehold;
												if (this.m_CommuterHouseholds.TryGetComponent(entity, out commuterHousehold))
												{
													entity3 = commuterHousehold.m_OriginalFrom;
												}
												if (entity3 == Entity.Null)
												{
													entity3 = this.m_OutsideConnectionEntities[random.NextInt(this.m_OutsideConnectionEntities.Length)];
												}
											}
										}
										else if (this.m_HomelessHouseholds.HasComponent(entity))
										{
											entity3 = this.m_HomelessHouseholds[entity].m_TempHome;
										}
										if (flag)
										{
											if (flag2)
											{
												AreaVisitorEvent areaVisitorEvent = new AreaVisitorEvent
												{
													m_Citizen = entity2,
													m_Provider = nativeArray6[i].m_TargetAgent,
													m_Action = AreaVisitorActionType.Leave,
													m_Reason = AreaVisitorEventReason.HealthProblems,
													m_Source = AreaVisitorEventSource.Leisure,
													m_LastPossibleFrameAtLeave = nativeArray6[i].m_LastPossibleFrame
												};
												this.m_AreaVisitorEventQueue.Enqueue(areaVisitorEvent);
												this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity2);
											}
										}
										else
										{
											AreaVisitor areaVisitor;
											bool flag9 = CollectionUtils.TryGet<AreaVisitor>(nativeArray12, i, out areaVisitor) && LeisureUtils.IsOnLeisureDistrictRound(flag2, chunk.IsComponentEnabled<AreaVisitor>(ref this.m_AreaVisitorType, i), areaVisitor, ref this.m_LeisureStates);
											AttendingMeeting attendingMeeting;
											if (CollectionUtils.TryGet<AttendingMeeting>(nativeArray10, i, out attendingMeeting) && this.AttendMeeting(unfilteredChunkIndex, entity2, ref citizen, attendingMeeting, flag8, entity, currentBuilding, dynamicBuffer, ref random))
											{
												if (flag9)
												{
													AreaVisitorEvent areaVisitorEvent = new AreaVisitorEvent
													{
														m_Citizen = entity2,
														m_Provider = nativeArray6[i].m_TargetAgent,
														m_Action = AreaVisitorActionType.Leave,
														m_Reason = AreaVisitorEventReason.AttendMeeting,
														m_Source = AreaVisitorEventSource.Leisure,
														m_LastPossibleFrameAtLeave = nativeArray6[i].m_LastPossibleFrame
													};
													this.m_AreaVisitorEventQueue.Enqueue(areaVisitorEvent);
													this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity2);
												}
											}
											else
											{
												Worker worker = (flag3 ? nativeArray8[i] : default(Worker));
												Game.Citizens.Student student = (flag4 ? nativeArray9[i] : default(Game.Citizens.Student));
												bool flag10 = flag3 && !m_SmallCityJobs.Get().IsTodayOffDay(citizen, ref this.m_EconomyParameters, this.m_SimulationFrame, this.m_TimeData, population) && WorkerSystem.IsTimeToWork(citizen, worker, ref this.m_EconomyParameters, this.m_NormalizedTime);
												bool flag11 = flag4 && StudentSystem.IsTimeToStudy(citizen, student, ref this.m_EconomyParameters, this.m_NormalizedTime, this.m_SimulationFrame, this.m_TimeData, population);
												if ((flag10 || flag11) && !flag9)
												{
													if (flag2)
													{
														AreaVisitorEvent areaVisitorEvent = new AreaVisitorEvent
														{
															m_Citizen = entity2,
															m_Provider = nativeArray6[i].m_TargetAgent,
															m_Action = AreaVisitorActionType.Leave,
															m_Reason = (flag10 ? AreaVisitorEventReason.GoWork : AreaVisitorEventReason.GoSchool),
															m_Source = AreaVisitorEventSource.Leisure,
															m_LastPossibleFrameAtLeave = nativeArray6[i].m_LastPossibleFrame
														};
														this.m_AreaVisitorEventQueue.Enqueue(areaVisitorEvent);
														this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity2);
													}
												}
												else
												{
													Entity entity4 = (flag5 ? nativeArray13[i].m_Car : default(Entity));
													if (this.CheckSleep(i, entity2, ref citizen, currentBuilding, entity3, dynamicBuffer, ref this.m_EconomyParameters, flag3, worker, flag4, student, flag8, entity4))
													{
														if (flag2)
														{
															AreaVisitorEvent areaVisitorEvent = new AreaVisitorEvent
															{
																m_Citizen = entity2,
																m_Provider = nativeArray6[i].m_TargetAgent,
																m_Action = AreaVisitorActionType.Leave,
																m_Reason = AreaVisitorEventReason.GoSleep,
																m_Source = AreaVisitorEventSource.Leisure,
																m_LastPossibleFrameAtLeave = nativeArray6[i].m_LastPossibleFrame
															};
															this.m_AreaVisitorEventQueue.Enqueue(areaVisitorEvent);
															this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity2);
														}
													}
													else
													{
														if (age == CitizenAge.Adult || age == CitizenAge.Elderly)
														{
															HouseholdNeed householdNeed = this.m_HouseholdNeeds[entity];
															if (!flag9 && m_SmallCityShopping.Get().CanShop(entity2, householdNeed.m_Resource) && this.m_Transforms.HasComponent(currentBuilding))
															{
																this.GoShopping(unfilteredChunkIndex, entity2, flag8, entity, householdNeed, this.m_Transforms[currentBuilding].m_Position);
																householdNeed.m_Resource = Resource.NoResource;
																this.m_HouseholdNeeds[entity] = householdNeed;
																if (flag2)
																{
																	AreaVisitorEvent areaVisitorEvent = new AreaVisitorEvent
																	{
																		m_Citizen = entity2,
																		m_Provider = nativeArray6[i].m_TargetAgent,
																		m_Action = AreaVisitorActionType.Leave,
																		m_Reason = AreaVisitorEventReason.GoShopping,
																		m_Source = AreaVisitorEventSource.Leisure,
																		m_LastPossibleFrameAtLeave = nativeArray6[i].m_LastPossibleFrame
																	};
																	this.m_AreaVisitorEventQueue.Enqueue(areaVisitorEvent);
																	this.m_CommandBuffer.RemoveComponent<Leisure>(unfilteredChunkIndex, entity2);
																	goto IL_0A0B;
																}
																goto IL_0A0B;
															}
														}
														if (!flag2 && this.DoLeisure(unfilteredChunkIndex, i, entity2, entity, currentBuilding, entity3, flag6, ref citizen, population, ref random, ref this.m_EconomyParameters, flag3, worker, flag4, student, ref nativeArray11))
														{
															nativeArray2[i] = citizen;
														}
														else if (!flag2)
														{
															if (currentBuilding != entity3)
															{
																this.GoHome(entity2, entity3, dynamicBuffer, currentBuilding, flag8);
															}
															else
															{
																this.ReleaseCar(unfilteredChunkIndex, entity2, flag8, entity4, entity3);
															}
														}
													}
												}
											}
										}
									}
								}
							}
						}
					}
					IL_0A0B:;
				}
			}

			void IJobChunk.Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
			{
				this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
			}

			[ReadOnly]
			public EntityTypeHandle m_EntityType;

			public ComponentTypeHandle<Citizen> m_CitizenType;

			[ReadOnly]
			public ComponentTypeHandle<HouseholdMember> m_HouseholdMemberType;

			[ReadOnly]
			public ComponentTypeHandle<CurrentBuilding> m_CurrentBuildingType;

			[ReadOnly]
			public ComponentTypeHandle<HealthProblem> m_HealthProblemType;

			public BufferTypeHandle<TripNeeded> m_TripType;

			[ReadOnly]
			public ComponentTypeHandle<Leisure> m_LeisureType;

			[ReadOnly]
			public ComponentTypeHandle<Criminal> m_CriminalType;

			[ReadOnly]
			public ComponentTypeHandle<Worker> m_WorkerType;

			[ReadOnly]
			public ComponentTypeHandle<Game.Citizens.Student> m_StudentType;

			[ReadOnly]
			public ComponentTypeHandle<AttendingMeeting> m_AttendingMeetingType;

			[ReadOnly]
			public ComponentTypeHandle<CarKeeper> m_CarKeeperType;

			public ComponentTypeHandle<LeisureSeekerCooldown> m_LeisureSeekerCooldownType;

			[ReadOnly]
			public ComponentTypeHandle<AreaVisitor> m_AreaVisitorType;

			[NativeDisableParallelForRestriction]
			public ComponentLookup<HouseholdNeed> m_HouseholdNeeds;

			[ReadOnly]
			public ComponentLookup<Household> m_Households;

			[ReadOnly]
			public ComponentLookup<PropertyRenter> m_PropertyRenters;

			[ReadOnly]
			public ComponentLookup<Game.Objects.Transform> m_Transforms;

			public float m_MaxParkingSearchDistance;

			[NativeDisableParallelForRestriction]
			public ComponentLookup<Game.Vehicles.PersonalCar> m_PersonalCars;

			[ReadOnly]
			public ComponentLookup<ParkedCar> m_ParkedCarData;

			[ReadOnly]
			public ComponentLookup<MovingAway> m_MovingAway;

			[ReadOnly]
			public ComponentLookup<TouristHousehold> m_TouristHouseholds;

			[ReadOnly]
			public ComponentLookup<HomelessHousehold> m_HomelessHouseholds;

			[ReadOnly]
			public ComponentLookup<Game.Objects.OutsideConnection> m_OutsideConnections;

			[ReadOnly]
			public ComponentLookup<OutsideConnectionData> m_OutsideConnectionDatas;

			[ReadOnly]
			public ComponentLookup<InDanger> m_InDangerData;

			[NativeDisableParallelForRestriction]
			public ComponentLookup<CoordinatedMeeting> m_Meetings;

			[ReadOnly]
			public BufferLookup<CoordinatedMeetingAttendee> m_Attendees;

			[ReadOnly]
			public BufferLookup<HaveCoordinatedMeetingData> m_MeetingDatas;

			[ReadOnly]
			public ComponentLookup<PrefabRef> m_Prefabs;

			[ReadOnly]
			public BufferLookup<Game.Buildings.Student> m_BuildingStudents;

			[ReadOnly]
			public ComponentLookup<Population> m_PopulationData;

			[ReadOnly]
			public BufferLookup<OwnedVehicle> m_OwnedVehicles;

			[ReadOnly]
			public ComponentLookup<CommuterHousehold> m_CommuterHouseholds;

			[ReadOnly]
			public EntityArchetype m_HouseholdArchetype;

			[ReadOnly]
			public NativeList<Entity> m_OutsideConnectionEntities;

			[ReadOnly]
			public EconomyParameterData m_EconomyParameters;

			[ReadOnly]
			public LeisureParametersData m_LeisureParameters;

			[ReadOnly]
			public LeisureConfigData m_LeisureConfig;

			public float m_NormalizedTime;

			public uint m_SimulationFrame;

			public EntityCommandBuffer.ParallelWriter m_CommandBuffer;

			public NativeQueue<Entity>.ParallelWriter m_CarReserverQueue;

			public NativeQueue<Entity>.ParallelWriter m_MailSenderQueue;

			public NativeQueue<Entity>.ParallelWriter m_SleepQueue;

			public NativeQueue<AreaVisitorEvent>.ParallelWriter m_AreaVisitorEventQueue;

			public NativeQueue<VisitorLeftEvent>.ParallelWriter m_VisitorLeftQueue;

			[ReadOnly]
			public ComponentLookup<CurrentVisit> m_CurrentVisits;

			[ReadOnly]
			public ComponentLookup<LeisureState> m_LeisureStates;

			public TimeData m_TimeData;

			public Entity m_PopulationEntity;

			public RandomSeed m_RandomSeed;

			public NativeQueue<int>.ParallelWriter m_LeisureDecisionCounterQueue;

			public bool m_LeisureDecisionCounterOn;

			public NativeQueue<int>.ParallelWriter m_SeekQueue;

			public SmallCity<SCJob> m_SmallCityJobs;
			public SmallCity<SCLeisure> m_SmallCityLeisure;
			public SmallCity<SCShopping> m_SmallCityShopping;
		}

		private struct TypeHandle
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void __AssignHandles(ref SystemState state)
			{
				this.__Game_Citizens_Citizen_RW_ComponentTypeHandle = state.GetComponentTypeHandle<Citizen>(false);
				this.__Game_Citizens_CurrentBuilding_RO_ComponentTypeHandle = state.GetComponentTypeHandle<CurrentBuilding>(true);
				this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
				this.__Game_Citizens_HouseholdMember_RO_ComponentTypeHandle = state.GetComponentTypeHandle<HouseholdMember>(true);
				this.__Game_Citizens_HealthProblem_RO_ComponentTypeHandle = state.GetComponentTypeHandle<HealthProblem>(true);
				this.__Game_Citizens_TripNeeded_RW_BufferTypeHandle = state.GetBufferTypeHandle<TripNeeded>(false);
				this.__Game_Citizens_Leisure_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Leisure>(true);
				this.__Game_Citizens_Criminal_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Criminal>(true);
				this.__Game_Citizens_Worker_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Worker>(true);
				this.__Game_Citizens_Student_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Game.Citizens.Student>(true);
				this.__Game_Citizens_AttendingMeeting_RO_ComponentTypeHandle = state.GetComponentTypeHandle<AttendingMeeting>(true);
				this.__Game_Citizens_CarKeeper_RO_ComponentTypeHandle = state.GetComponentTypeHandle<CarKeeper>(true);
				this.__Game_Citizens_LeisureSeekerCooldown_RW_ComponentTypeHandle = state.GetComponentTypeHandle<LeisureSeekerCooldown>(false);
				this.__Game_Citizens_AreaVisitor_RO_ComponentTypeHandle = state.GetComponentTypeHandle<AreaVisitor>(true);
				this.__Game_Citizens_HouseholdNeed_RW_ComponentLookup = state.GetComponentLookup<HouseholdNeed>(false);
				this.__Game_Citizens_Household_RO_ComponentLookup = state.GetComponentLookup<Household>(true);
				this.__Game_Buildings_PropertyRenter_RO_ComponentLookup = state.GetComponentLookup<PropertyRenter>(true);
				this.__Game_Objects_Transform_RO_ComponentLookup = state.GetComponentLookup<Game.Objects.Transform>(true);
				this.__Game_Vehicles_PersonalCar_RW_ComponentLookup = state.GetComponentLookup<Game.Vehicles.PersonalCar>(false);
				this.__Game_Vehicles_ParkedCar_RO_ComponentLookup = state.GetComponentLookup<ParkedCar>(true);
				this.__Game_Agents_MovingAway_RO_ComponentLookup = state.GetComponentLookup<MovingAway>(true);
				this.__Game_Citizens_TouristHousehold_RO_ComponentLookup = state.GetComponentLookup<TouristHousehold>(true);
				this.__Game_Citizens_HomelessHousehold_RO_ComponentLookup = state.GetComponentLookup<HomelessHousehold>(true);
				this.__Game_Objects_OutsideConnection_RO_ComponentLookup = state.GetComponentLookup<Game.Objects.OutsideConnection>(true);
				this.__Game_Events_InDanger_RO_ComponentLookup = state.GetComponentLookup<InDanger>(true);
				this.__Game_Citizens_CoordinatedMeetingAttendee_RO_BufferLookup = state.GetBufferLookup<CoordinatedMeetingAttendee>(true);
				this.__Game_Citizens_CoordinatedMeeting_RW_ComponentLookup = state.GetComponentLookup<CoordinatedMeeting>(false);
				this.__Game_Prefabs_HaveCoordinatedMeetingData_RO_BufferLookup = state.GetBufferLookup<HaveCoordinatedMeetingData>(true);
				this.__Game_Prefabs_PrefabRef_RO_ComponentLookup = state.GetComponentLookup<PrefabRef>(true);
				this.__Game_Buildings_Student_RO_BufferLookup = state.GetBufferLookup<Game.Buildings.Student>(true);
				this.__Game_City_Population_RO_ComponentLookup = state.GetComponentLookup<Population>(true);
				this.__Game_Prefabs_OutsideConnectionData_RO_ComponentLookup = state.GetComponentLookup<OutsideConnectionData>(true);
				this.__Game_Vehicles_OwnedVehicle_RO_BufferLookup = state.GetBufferLookup<OwnedVehicle>(true);
				this.__Game_Citizens_CommuterHousehold_RO_ComponentLookup = state.GetComponentLookup<CommuterHousehold>(true);
				this.__Game_Citizens_CurrentVisit_RO_ComponentLookup = state.GetComponentLookup<CurrentVisit>(true);
				this.__Game_Citizens_LeisureState_RO_ComponentLookup = state.GetComponentLookup<LeisureState>(true);
				this.__Game_Citizens_CarKeeper_RW_ComponentLookup = state.GetComponentLookup<CarKeeper>(false);
				this.__Game_Citizens_HouseholdMember_RO_ComponentLookup = state.GetComponentLookup<HouseholdMember>(true);
				this.__Game_Areas_DistrictModifier_RO_BufferLookup = state.GetBufferLookup<DistrictModifier>(true);
				this.__Game_Areas_CurrentDistrict_RO_ComponentLookup = state.GetComponentLookup<CurrentDistrict>(true);
				this.__Game_Areas_CurrentOverlayDistrict_RO_ComponentLookup = state.GetComponentLookup<CurrentOverlayDistrict>(true);
				this.__Game_Citizens_Citizen_RO_ComponentLookup = state.GetComponentLookup<Citizen>(true);
				this.__Game_Citizens_BicycleOwner_RO_ComponentLookup = state.GetComponentLookup<BicycleOwner>(true);
				this.__Game_Citizens_CurrentBuilding_RO_ComponentLookup = state.GetComponentLookup<CurrentBuilding>(true);
				this.__Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup = state.GetComponentLookup<SpawnableBuildingData>(true);
				this.__Game_Prefabs_MailAccumulationData_RO_ComponentLookup = state.GetComponentLookup<MailAccumulationData>(true);
				this.__Game_Prefabs_ServiceObjectData_RO_ComponentLookup = state.GetComponentLookup<ServiceObjectData>(true);
				this.__Game_Citizens_MailSender_RW_ComponentLookup = state.GetComponentLookup<MailSender>(false);
				this.__Game_Buildings_MailProducer_RW_ComponentLookup = state.GetComponentLookup<MailProducer>(false);
				this.__Game_Buildings_CitizenPresence_RW_ComponentLookup = state.GetComponentLookup<CitizenPresence>(false);
			}

			public ComponentTypeHandle<Citizen> __Game_Citizens_Citizen_RW_ComponentTypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<CurrentBuilding> __Game_Citizens_CurrentBuilding_RO_ComponentTypeHandle;

			[ReadOnly]
			public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<HouseholdMember> __Game_Citizens_HouseholdMember_RO_ComponentTypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<HealthProblem> __Game_Citizens_HealthProblem_RO_ComponentTypeHandle;

			public BufferTypeHandle<TripNeeded> __Game_Citizens_TripNeeded_RW_BufferTypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<Leisure> __Game_Citizens_Leisure_RO_ComponentTypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<Criminal> __Game_Citizens_Criminal_RO_ComponentTypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<Worker> __Game_Citizens_Worker_RO_ComponentTypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<Game.Citizens.Student> __Game_Citizens_Student_RO_ComponentTypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<AttendingMeeting> __Game_Citizens_AttendingMeeting_RO_ComponentTypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<CarKeeper> __Game_Citizens_CarKeeper_RO_ComponentTypeHandle;

			public ComponentTypeHandle<LeisureSeekerCooldown> __Game_Citizens_LeisureSeekerCooldown_RW_ComponentTypeHandle;

			[ReadOnly]
			public ComponentTypeHandle<AreaVisitor> __Game_Citizens_AreaVisitor_RO_ComponentTypeHandle;

			public ComponentLookup<HouseholdNeed> __Game_Citizens_HouseholdNeed_RW_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<Household> __Game_Citizens_Household_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<PropertyRenter> __Game_Buildings_PropertyRenter_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<Game.Objects.Transform> __Game_Objects_Transform_RO_ComponentLookup;

			public ComponentLookup<Game.Vehicles.PersonalCar> __Game_Vehicles_PersonalCar_RW_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<ParkedCar> __Game_Vehicles_ParkedCar_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<MovingAway> __Game_Agents_MovingAway_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<TouristHousehold> __Game_Citizens_TouristHousehold_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<HomelessHousehold> __Game_Citizens_HomelessHousehold_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<Game.Objects.OutsideConnection> __Game_Objects_OutsideConnection_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<InDanger> __Game_Events_InDanger_RO_ComponentLookup;

			[ReadOnly]
			public BufferLookup<CoordinatedMeetingAttendee> __Game_Citizens_CoordinatedMeetingAttendee_RO_BufferLookup;

			public ComponentLookup<CoordinatedMeeting> __Game_Citizens_CoordinatedMeeting_RW_ComponentLookup;

			[ReadOnly]
			public BufferLookup<HaveCoordinatedMeetingData> __Game_Prefabs_HaveCoordinatedMeetingData_RO_BufferLookup;

			[ReadOnly]
			public ComponentLookup<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentLookup;

			[ReadOnly]
			public BufferLookup<Game.Buildings.Student> __Game_Buildings_Student_RO_BufferLookup;

			[ReadOnly]
			public ComponentLookup<Population> __Game_City_Population_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<OutsideConnectionData> __Game_Prefabs_OutsideConnectionData_RO_ComponentLookup;

			[ReadOnly]
			public BufferLookup<OwnedVehicle> __Game_Vehicles_OwnedVehicle_RO_BufferLookup;

			[ReadOnly]
			public ComponentLookup<CommuterHousehold> __Game_Citizens_CommuterHousehold_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<CurrentVisit> __Game_Citizens_CurrentVisit_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<LeisureState> __Game_Citizens_LeisureState_RO_ComponentLookup;

			public ComponentLookup<CarKeeper> __Game_Citizens_CarKeeper_RW_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<HouseholdMember> __Game_Citizens_HouseholdMember_RO_ComponentLookup;

			[ReadOnly]
			public BufferLookup<DistrictModifier> __Game_Areas_DistrictModifier_RO_BufferLookup;

			[ReadOnly]
			public ComponentLookup<CurrentDistrict> __Game_Areas_CurrentDistrict_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<CurrentOverlayDistrict> __Game_Areas_CurrentOverlayDistrict_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<Citizen> __Game_Citizens_Citizen_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<BicycleOwner> __Game_Citizens_BicycleOwner_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<CurrentBuilding> __Game_Citizens_CurrentBuilding_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<SpawnableBuildingData> __Game_Prefabs_SpawnableBuildingData_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<MailAccumulationData> __Game_Prefabs_MailAccumulationData_RO_ComponentLookup;

			[ReadOnly]
			public ComponentLookup<ServiceObjectData> __Game_Prefabs_ServiceObjectData_RO_ComponentLookup;

			public ComponentLookup<MailSender> __Game_Citizens_MailSender_RW_ComponentLookup;

			public ComponentLookup<MailProducer> __Game_Buildings_MailProducer_RW_ComponentLookup;

			public ComponentLookup<CitizenPresence> __Game_Buildings_CitizenPresence_RW_ComponentLookup;
		}
	}
}

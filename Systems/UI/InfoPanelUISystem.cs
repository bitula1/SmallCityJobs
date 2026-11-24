using BitulaMod.SmallCity;
using Colossal.UI.Binding;
using Game;
using Game.Citizens;
using Game.City;
using Game.Prefabs;
using Game.Simulation;
using Game.UI;
using Game.UI.InGame;
using System;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Game.Economy;

namespace BitulaMod.Systems.UI {
    public partial class InfoPanelUISystem : UISystemBase
    {
        public override int GetUpdateInterval(SystemUpdatePhase phase) {
            return 64;
        }

        private SelectedInfoUISystem m_SelectedInfoUISystem;
        private ValueBinding<string> m_WorkHoursBinding;
        private ValueBinding<string> m_SleepHoursBinding;
        private ValueBinding<string> m_ShoppingHoursBinding;
        private ValueBinding<string> m_LeisureHoursBinding;
        private ValueBinding<string> m_StudyHoursBinding;
        private ValueBinding<uint> m_LastDayResourceCostBinding;
        private ValueBinding<uint> m_RemainingDaysOff;
        private ValueBinding<bool> m_DaysOff;
        private ValueBinding<bool> m_IsHouseholdSelectedBinding;
        private ValueBinding<int> m_ResourceAmountBinding;
        private ValueBinding<int> m_AvailabilityAmountBinding;
        private ValueBinding<string> m_OutputResourceBinding;
        private ValueBinding<int> m_MaxAvailabilityAmountBinding;
        private EntityQuery m_EconomyParameterQuery;
        private SimulationSystem m_SimulationSystem;
        private CitySystem m_CitySystem;
        private EntityQuery m_TimeQuery;
        private Game.Common.TimeData m_TimeData;
        private SmallCity<SCJob> m_SmallCityJobs;
        private SmallCity<SCShopping> m_SmallCityShopping;
        private SmallCity<SCLeisure> m_SmallCityLeisure;
        private TimeSystem m_TimeSystem;
        private SmallCity<SCSleep> m_Sleep;
        private SmallCity<SCStudy> m_Study;
        private SCBuildingsInfo m_BuildingsInfo;


        protected override void OnCreate()
        {
            base.OnCreate();

            m_SelectedInfoUISystem =
                World.GetOrCreateSystemManaged<SelectedInfoUISystem>();

            m_EconomyParameterQuery = GetEntityQuery(
                ComponentType.ReadOnly<EconomyParameterData>()
            );

            m_Sleep = SmallCity<SCSleep>.Create(ref base.CheckedStateRef);
            m_Study = SmallCity<SCStudy>.Create(ref base.CheckedStateRef);
            m_BuildingsInfo = new SCBuildingsInfo().Create(ref base.CheckedStateRef);

            m_SimulationSystem =  World.GetOrCreateSystemManaged<SimulationSystem>();
            m_TimeSystem = World.GetOrCreateSystemManaged<TimeSystem>();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_TimeQuery = GetEntityQuery(ComponentType.ReadOnly<Game.Common.TimeData>());
            m_WorkHoursBinding = new ValueBinding<string>("BitulaMod", "workHours", "");
            AddBinding(m_WorkHoursBinding);
            m_SleepHoursBinding = new ValueBinding<string>("BitulaMod", "sleepHours", "");
            AddBinding(m_SleepHoursBinding);
            m_ShoppingHoursBinding = new ValueBinding<string>("BitulaMod", "shoppingHours", "");
            AddBinding(m_ShoppingHoursBinding);
            m_LeisureHoursBinding = new ValueBinding<string>("BitulaMod", "leisureHours", "");
            AddBinding(m_LeisureHoursBinding);
            m_StudyHoursBinding = new ValueBinding<string>("BitulaMod", "studyHours", "");
            AddBinding(m_StudyHoursBinding);
            m_LastDayResourceCostBinding = new ValueBinding<uint>("BitulaMod", "lastDayResourceCost", 0);
            AddBinding(m_LastDayResourceCostBinding);
            m_IsHouseholdSelectedBinding = new ValueBinding<bool>("BitulaMod", "isHouseholdSelected", false);
            AddBinding(m_IsHouseholdSelectedBinding);
            m_DaysOff = new ValueBinding<bool>("BitulaMod", "isDaysOff", false);
            AddBinding(m_DaysOff);
            m_RemainingDaysOff = new ValueBinding<uint>("BitulaMod", "remainingDaysOff", 0);
            AddBinding(m_RemainingDaysOff);
            m_ResourceAmountBinding = new ValueBinding<int>("BitulaMod", "resourceAmount", -1);
            AddBinding(m_ResourceAmountBinding);
            m_AvailabilityAmountBinding = new ValueBinding<int>("BitulaMod", "availabilityAmount", -1);
            AddBinding(m_AvailabilityAmountBinding);
            m_OutputResourceBinding = new ValueBinding<string>("BitulaMod", "outputResource", "");
            AddBinding(m_OutputResourceBinding);
            m_MaxAvailabilityAmountBinding = new ValueBinding<int>("BitulaMod", "maxAvailabilityAmount", -1);
            AddBinding(m_MaxAvailabilityAmountBinding);

            RequireForUpdate(m_TimeQuery);
            Mod.log.Info("WorkShiftUISystem created successfully");

        }

        protected override void OnUpdate()
        {
            m_SmallCityJobs = SmallCity<SCJob>.Create();
            updatePrevResourceCost();
            updateWorkHours();
            updateSleepHours();
            updateShopHours();
            updateLeisureHours();
            updateStudyHours();
            UpdateDaysOff();
            updateBuildingAvailability();

        }

        private static string FormatTime(float normalizedTime)
        {
            int totalMinutes =
                (int)math.round(math.frac(normalizedTime) * 1440f);

            totalMinutes %= 1440;

            int hour = totalMinutes / 60;
            int minute = totalMinutes % 60;

            return $"{hour:00}:{minute:00}";
        }

        private void updatePrevResourceCost()
        {
            Entity selectedEntity =
                m_SelectedInfoUISystem.selectedEntity;

            if (selectedEntity == Entity.Null ||
                !EntityManager.Exists(selectedEntity))
            {
                m_WorkHoursBinding.Update("");
                m_LastDayResourceCostBinding.Update(0);
                return;
            }

            bool isHouseholdSelected =
                selectedEntity != Entity.Null &&
                EntityManager.Exists(selectedEntity) &&
                EntityManager.HasComponent<Game.Citizens.Household>(selectedEntity);

            m_IsHouseholdSelectedBinding.Update(isHouseholdSelected);

            Entity citizenEntity = selectedEntity;

            // A selected rendered human may refer to the actual citizen entity.
            if (EntityManager.HasComponent<Game.Creatures.Resident>(
                selectedEntity))
            {
                Game.Creatures.Resident resident =
                    EntityManager.GetComponentData<Game.Creatures.Resident>(
                        selectedEntity);

                citizenEntity = resident.m_Citizen;
            }

            // Update household resource cost.
            uint lastDayResourceCost = 0;
            Entity householdEntity = Entity.Null;

            // The household/family itself is selected.
            if (EntityManager.HasComponent<Household>(selectedEntity))
            {
                householdEntity = selectedEntity;
            }
            // An individual or rendered citizen is selected.
            else if (citizenEntity != Entity.Null &&
                     EntityManager.Exists(citizenEntity) &&
                     EntityManager.HasComponent<HouseholdMember>(
                         citizenEntity))
            {
                HouseholdMember member =
                    EntityManager.GetComponentData<HouseholdMember>(
                        citizenEntity);

                householdEntity = member.m_Household;
            }

            if (householdEntity != Entity.Null &&
                EntityManager.Exists(householdEntity) &&
                EntityManager.HasComponent<Household>(
                    householdEntity))
            {
                Household household =
                    EntityManager.GetComponentData<Household>(
                        householdEntity);

                lastDayResourceCost =
                    household.m_ShoppedValueLastDay;
            }

            m_LastDayResourceCostBinding.Update(
                lastDayResourceCost);
        }
        public int GetRemainingOffDays(Citizen citizen, ref EconomyParameterData economyParameters, uint frame,
            Game.Common.TimeData timeData, int population) {

            int vanillaThreshold = math.min(
                40,
                Mathf.RoundToInt(
                    100f / math.max(
                        1f,
                        math.sqrt(economyParameters.m_TrafficReduction * (float)population))));

            int threshold = vanillaThreshold;

            if (Mod.Settings.ReducedDaysOff) {
                int passedMilestones = math.max(0, population - 1) / Mod.Settings.JobSeekerMilestone;
                int appliedPercentage = math.min(100, passedMilestones * Mod.Settings.JobSeekerFailureIncrement);

                const int smallCityThreshold = 79;

                threshold = Mathf.RoundToInt(math.lerp(
                    smallCityThreshold,
                    vanillaThreshold,
                    appliedPercentage / 100f));
            }

            int currentDay = TimeSystem.GetDay(frame, timeData);
            int offDays = 0;

            for (int day = currentDay; ; day++) {
                bool isOffDay =
                    Unity.Mathematics.Random.CreateFromIndex(
                        (uint)((int)citizen.m_PseudoRandom + day))
                    .NextInt(100) > threshold;

                if (!isOffDay)
                    break;

                offDays++;
            }

            return offDays;
        }




        private void UpdateDaysOff() {
            Entity citizenEntity =  m_SelectedInfoUISystem.selectedEntity;
            if (citizenEntity == Entity.Null ||
                !EntityManager.Exists(citizenEntity) ||
                !EntityManager.HasComponent<Citizen>(citizenEntity) ||
                !EntityManager.HasComponent<Worker>(citizenEntity)) {

                m_DaysOff.Update(false);
                m_RemainingDaysOff.Update(0);
                return;
            }
            m_TimeData = m_TimeQuery.GetSingleton<Game.Common.TimeData>();


            Citizen citizen =
                EntityManager.GetComponentData<Citizen>(citizenEntity);

            EconomyParameterData economyParameters =
                m_EconomyParameterQuery.GetSingleton<EconomyParameterData>();

            Population populationData =
                EntityManager.GetComponentData<Population>(m_CitySystem.City);

            int population = populationData.m_Population;
            uint frame = m_SimulationSystem.frameIndex;

            bool isDaysOff = m_SmallCityJobs.Get().IsTodayOffDay(
                citizen,
                ref economyParameters,
                frame,
                m_TimeData,
                population);

            m_DaysOff.Update(isDaysOff);

            if (isDaysOff) {
                int remainingOffDays = GetRemainingOffDays(
                    citizen,
                    ref economyParameters,
                    frame,
                    m_TimeData,
                    population);

                m_RemainingDaysOff.Update(
                    (uint)math.max(0, remainingOffDays - 1));
            } else {
                m_RemainingDaysOff.Update(0);
            }
        }

        public bool IsTodayOffDay(Entity citizenEntity) {
            m_TimeData = m_TimeQuery.GetSingleton<Game.Common.TimeData>();


            Citizen citizen =
                EntityManager.GetComponentData<Citizen>(citizenEntity);

            EconomyParameterData economyParameters =
                m_EconomyParameterQuery.GetSingleton<EconomyParameterData>();

            Population populationData =
                EntityManager.GetComponentData<Population>(m_CitySystem.City);

            int population = populationData.m_Population;
            uint frame = m_SimulationSystem.frameIndex;

            return m_SmallCityJobs.Get().IsTodayOffDay(
                citizen,
                ref economyParameters,
                frame,
                m_TimeData,
                population);
        }

        private void updateShopHours() {
            m_SmallCityShopping = SmallCity<SCShopping>.Create(ref base.CheckedStateRef);
            Entity citizenEntity =
                m_SelectedInfoUISystem.selectedEntity;
            if (!m_SmallCityShopping.Get().HasShoppingSchedule(citizenEntity)) {
                m_ShoppingHoursBinding.Update("");
                return;
            }
            uint startFrame = m_SmallCityShopping.Get().GetShoppingStartFrame(citizenEntity);
            uint endFrame = m_SmallCityShopping.Get().GetShoppingEndFrame(citizenEntity);

            string shoppingHours = $"{FormatSimulationTime(startFrame)}-{FormatSimulationTime(endFrame)}";
            m_ShoppingHoursBinding.Update(shoppingHours);

        }

        private void updateLeisureHours() {
            m_SmallCityLeisure = SmallCity<SCLeisure>.Create(ref base.CheckedStateRef);
            Entity citizenEntity =
                m_SelectedInfoUISystem.selectedEntity;
            if (!m_SmallCityLeisure.Get().HasLeisureSchedule(citizenEntity)) {
                m_LeisureHoursBinding.Update("");
                return;
            }
            uint startFrame = m_SmallCityLeisure.Get().GetLeisureStartFrame(citizenEntity);
            uint endFrame = m_SmallCityLeisure.Get().GetLeisureEndFrame(citizenEntity);

            string leisureHours = $"{FormatSimulationTime(startFrame)}-{FormatSimulationTime(endFrame)}";
            m_LeisureHoursBinding.Update(leisureHours);
        }       

        private string FormatSimulationTime(uint frame) {
            long frameDifference = (long)frame - m_SimulationSystem.frameIndex;

            double minutes = m_TimeSystem.normalizedTime * 1440d
                + frameDifference * 1440d / SCCommon.m_kFramesPerDay;

            int minuteOfDay = (int)(((long)Math.Floor(minutes) % 1440 + 1440) % 1440);

            return $"{minuteOfDay / 60:00}:{minuteOfDay % 60:00}";
        }

        private void updateWorkHours()
        {
            Entity citizenEntity =
                m_SelectedInfoUISystem.selectedEntity;
            if (citizenEntity == Entity.Null ||
                !EntityManager.Exists(citizenEntity) ||
                !EntityManager.HasComponent<Citizen>(
                    citizenEntity) ||
                !EntityManager.HasComponent<Worker>(
                    citizenEntity) ||
                m_EconomyParameterQuery.IsEmptyIgnoreFilter)
            {
                m_WorkHoursBinding.Update("");
                return;
            }

            Citizen citizen =
                EntityManager.GetComponentData<Citizen>(
                    citizenEntity);

            Worker worker =
                EntityManager.GetComponentData<Worker>(
                    citizenEntity);

            EconomyParameterData economyParameters =
                m_EconomyParameterQuery
                    .GetSingleton<EconomyParameterData>();

            float2 workTime = WorkerSystem.GetTimeToWork(
                citizen,
                worker,
                ref economyParameters,
                true
            );

            string workHours =
                $"{FormatTime(workTime.x)}-{FormatTime(workTime.y)}";

            m_WorkHoursBinding.Update(workHours);
        }

        private void updateSleepHours() {
            m_Sleep.Update(ref base.CheckedStateRef);
            Entity citizen = m_SelectedInfoUISystem.selectedEntity;

            if (!m_Sleep.CitizenExists(citizen)) {
                m_SleepHoursBinding.Update("");
                return;
            }
           
            float2 sleepTime = m_Sleep.Get().GetSleepTime(citizen);
            string sleepHours =  $"{FormatTime(sleepTime.x)}-{FormatTime(sleepTime.y)}";
            m_SleepHoursBinding.Update(sleepHours);
        }

        private void updateStudyHours() {
            m_Study.Update(ref base.CheckedStateRef);
            Entity citizen = m_SelectedInfoUISystem.selectedEntity;

            if (!m_Study.CitizenExists(citizen) || !m_Study.Get().IsStudent(citizen)) {
                m_StudyHoursBinding.Update("");
                return;
            }

            float2 studyTime = m_Study.Get().GetStudyTime(citizen);
            string studyHours = $"{FormatTime(studyTime.x)}-{FormatTime(studyTime.y)}";
            m_StudyHoursBinding.Update(studyHours);
        }

        private void updateBuildingAvailability() {
            m_BuildingsInfo.Update(ref base.CheckedStateRef);

            int resourceAmount = -1;
            int availabilityAmount = -1;
            string outputResource = "";
            int maxAvailabilityAmount = -1;

            Entity selectedEntity = m_SelectedInfoUISystem.selectedEntity;

            if (selectedEntity != Entity.Null && EntityManager.Exists(selectedEntity)) {
                Entity building = m_BuildingsInfo.GetBuilding(selectedEntity);

                if (m_BuildingsInfo.IsBuilding(building)) {
                    Resource resource = m_BuildingsInfo.GetOutputResource(building);

                    if (resource != Resource.NoResource) {
                        resourceAmount = m_BuildingsInfo.GetResourceAmount(building, resource);
                        availabilityAmount = m_BuildingsInfo.GetAvailabilityAmount(building, resource);
                        maxAvailabilityAmount = m_BuildingsInfo.GetMaxAvailabilityAmount(building, resource);
                        outputResource = resource.ToString();
                    }
                }
            }

            m_ResourceAmountBinding.Update(resourceAmount);
            m_AvailabilityAmountBinding.Update(availabilityAmount);
            m_OutputResourceBinding.Update(outputResource);
            m_MaxAvailabilityAmountBinding.Update(maxAvailabilityAmount);
        }


    }
}
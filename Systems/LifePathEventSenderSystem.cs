using Colossal.Localization;
using Colossal.Logging;
using Game;
using Game.Buildings;
using Game.Prefabs;
using Game.SceneFlow;
using Game.Simulation;
using Game.Triggers;
using Game.UI;
using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine;
using Game.Common;
using BitulaMod.SmallCity;
using Game.Citizens;

namespace BitulaMod.Systems
{
    public partial class LifePathEventSenderSystem : GameSystemBase {

        public static ILog log = LogManager.GetLogger($"{nameof(BitulaMod)}.{nameof(Mod)}").SetShowsErrorsInUI(false);
        
        

        private Dictionary<CustomEventType, TriggerPrefab> m_EventPrefabs;
        private PrefabSystem m_PrefabSystem;
        private CreateChirpSystem m_CreateChirpSystem;
        private LifePathEventSystem m_LifePathEventSystem;
        private NativeQueue<CustomEvent> m_CustomEventQueue;
        private JobHandle m_ProducerDependency;
        private NameSystem m_NameSystem;
        private LocalizationManager m_LocaleManager;
        private readonly Dictionary<Entity, EventInfo> m_LastEvent = new();
        private readonly Dictionary<Entity, Dictionary<CustomEventType, MessageInfo>> m_Events = new();
        private ComponentLookup<PropertyRenter> m_PropertyRenters;
        private SimulationSystem m_SimulationSystem;
        private EntityQuery m_TimeDataQuery;
        private SCInfo<SCSleepInfo> m_SleepInfo;
        private readonly Dictionary<Entity, uint> m_LastDay = new();


        protected override void OnCreate() {
            base.OnCreate();
            m_LocaleManager = GameManager.instance.localizationManager;
            m_EventPrefabs = new Dictionary<CustomEventType, TriggerPrefab>();

            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_LifePathEventSystem = World.GetOrCreateSystemManaged<LifePathEventSystem>();
            m_CreateChirpSystem = World.GetOrCreateSystemManaged<CreateChirpSystem>();
            m_CustomEventQueue = new NativeQueue<CustomEvent>(Allocator.Persistent);
            m_NameSystem = World.GetOrCreateSystemManaged<NameSystem>();
            m_PropertyRenters = SystemAPI.GetComponentLookup<PropertyRenter>(true);
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_TimeDataQuery = GetEntityQuery(ComponentType.ReadOnly<TimeData>());
            m_SleepInfo = SCInfo<SCSleepInfo>.Create(ref CheckedStateRef);

            foreach (CustomEventType type in Enum.GetValues(typeof(CustomEventType))) {
                if (type == CustomEventType.None)
                    continue;

                TriggerPrefab prefab = ScriptableObject.CreateInstance<TriggerPrefab>();
                prefab.name = $"BitulaMod_{type}";

                Game.Prefabs.LifePathEvent lifePathComponent =
                    prefab.AddOrGetComponent<Game.Prefabs.LifePathEvent>();

                lifePathComponent.m_EventType = (LifePathEventType)type;
                lifePathComponent.m_IsChirp = true;

                RandomLocalization randomLocalization =
                    prefab.AddOrGetComponent<RandomLocalization>();

                randomLocalization.m_LocalizationID =
                    $"BitulaMod.LIFEPATH_{type}";

                m_PrefabSystem.AddPrefab(prefab);

                m_EventPrefabs[type] = prefab;
            }
        }

        

        protected override void OnDestroy()
        {
            if (m_CustomEventQueue.IsCreated)
                m_CustomEventQueue.Dispose();

            base.OnDestroy();
        }

        public NativeQueue<CustomEvent>.ParallelWriter GetQueueWriter()
        {
            return m_CustomEventQueue.AsParallelWriter();
        }

        public void AddProducer(JobHandle jobHandle)
        {
            m_ProducerDependency = JobHandle.CombineDependencies(m_ProducerDependency, jobHandle);
        }

        protected override void OnUpdate() {                       
            if (m_CustomEventQueue.IsEmpty())
                return;

            if (!m_ProducerDependency.IsCompleted)
            {
                return;
            }
            m_PropertyRenters.Update(this);
            m_SleepInfo.Update(ref CheckedStateRef);

            m_ProducerDependency.Complete();

            while (m_CustomEventQueue.TryDequeue(out CustomEvent cevent))
            {
                ResetMessagesOnNewDay(cevent.m_Citizen);
                SendCitizenEvent(cevent);
            }

            m_ProducerDependency = default;
        }

        public void SendCitizenEvent(CustomEvent cevent) {
            TriggerPrefab prefab = m_EventPrefabs[cevent.m_EventType];
            Entity eventPrefab = m_PrefabSystem.GetEntity(prefab);

            NativeQueue<LifePathEventCreationData> queue =
                m_LifePathEventSystem.GetQueue(out JobHandle deps);

            deps.Complete();

            MessageInfo message;

            if (!m_Events.TryGetValue(cevent.m_Citizen, out var citizenEvents)) {
                citizenEvents = new Dictionary<CustomEventType, MessageInfo>();
                m_Events.Add(cevent.m_Citizen, citizenEvents);
            }
            m_LastEvent.TryGetValue(cevent.m_Citizen, out EventInfo lastEvent);


            if (!citizenEvents.TryGetValue(cevent.m_EventType, out message)) {
                message = new MessageInfo(cevent, lastEvent);
                citizenEvents.Add(cevent.m_EventType, message);
            } else {
                message.SetEvent(cevent, lastEvent);
            }

            if (!message.canSend()) {
                return;
            }

            if (cevent.m_EventType != CustomEventType.DebugMessage && !message.HasHint(EventHint.CanRepeat)) {
                string eventKey = message.GetEventText();
                string lastEventKey = message.GetLastEventText();

                if (lastEventKey == eventKey)
                    return;                
            }

            Entity parameterEntity;

            if (cevent.m_Target != Entity.Null) {
                NativeQueue<ChirpCreationData> chirpQueue =
                    m_CreateChirpSystem.GetQueue(out JobHandle chirpDeps);

                chirpDeps.Complete();

                chirpQueue.Enqueue(new ChirpCreationData {
                    m_TriggerPrefab = eventPrefab,
                    m_Sender = cevent.m_Citizen,
                    m_Target = cevent.m_Target
                });


            } else {
                parameterEntity = EntityManager.CreateEntity();

                m_NameSystem.SetCustomName(
                    parameterEntity,
                    message.GetParameterText()
                );


                queue.Enqueue(new LifePathEventCreationData {
                    m_EventPrefab = eventPrefab,
                    m_Sender = cevent.m_Citizen,
                    m_Target = parameterEntity
                });
            }

            while (HasWatcherOfFirstSend(citizenEvents, message, out CustomEventType watcherType)) {
                citizenEvents.Remove(watcherType);
            }

            foreach (MessageInfo watcher in citizenEvents.Values) {
                watcher.StoreWatchedEvent(message);
            }

            message.MarkSent();

            if (message.CanRemove())
                citizenEvents.Remove(cevent.m_EventType);

            m_LastEvent[cevent.m_Citizen] = message.GetEventInfo();
        }
        private bool HasWatcherOfFirstSend(  Dictionary<CustomEventType, MessageInfo> citizenEvents,  MessageInfo message,  out CustomEventType watcherType) {

            foreach (var entry in citizenEvents) {
                if (entry.Value.IsSentThenWatch() && message.IsWatchedBy(entry.Value)) {
                    watcherType = entry.Key;
                    return true;
                }
            }

            watcherType = default;
            return false;
        }

        private void ResetMessagesOnNewDay(Entity citizen) {
            if (!EntityManager.HasComponent<Citizen>(citizen) || m_TimeDataQuery.IsEmptyIgnoreFilter)
                return;

            TimeData data = TimeData.GetSingleton(m_TimeDataQuery);
            uint day = m_SleepInfo.Get().GetDay(m_SimulationSystem.frameIndex, citizen, data);

            if (m_LastDay.TryGetValue(citizen, out uint lastDay) && lastDay == day)
                return;

            m_LastDay[citizen] = day;

            m_Events.Remove(citizen);
            m_LastEvent.Remove(citizen);
        }
    }
}

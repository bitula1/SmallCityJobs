using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using System.Reflection;
using Unity.Entities;
using HarmonyLib;
using BitulaMod.Systems;
using BitulaMod.Locale;
using Game.Prefabs;
using BitulaMod.Override;
using BitulaMod.Systems.UI;
using BitualaMod.Override;
using BitulaMode.Override;

namespace BitulaMod
{
    public class Mod : IMod
    {

        public static class HarmonyPatcher {
            private const string HarmonyId = "BitulaMod.SmallCityJobs";

            public static void PatchAll() {
                Harmony harmony = new Harmony(HarmonyId);
                harmony.PatchAll(Assembly.GetExecutingAssembly());
            }

            public static void UnpatchAll() {
                Harmony harmony = new Harmony(HarmonyId);
                harmony.UnpatchAll(HarmonyId);
            }
        }
        private LocaleEN m_Locale;
        private LocaleShoppingEN m_LocaleShopping;
        private LocaleLeisureEN m_LocaleLeisure;
        public static ILog log = LogManager.GetLogger($"{nameof(BitulaMod)}.{nameof(Mod)}").SetShowsErrorsInUI(false);
        private Setting m_Setting;
        public static Setting Settings { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info($"Village Life Started");
            log.Info(nameof(OnLoad));
            HarmonyPatcher.PatchAll();

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
                log.Info($"Current mod asset at {asset.path}");

            m_Setting = new Setting(this);
            Settings = m_Setting;
            m_Setting.RegisterInOptionsUI();
            AssetDatabase.global.LoadSettings(nameof(BitulaMod), m_Setting, new Setting(this));

            m_Locale = new LocaleEN(m_Setting);
            m_LocaleShopping = new LocaleShoppingEN(m_Setting);
            m_LocaleLeisure = new LocaleLeisureEN(m_Setting);

            var localizationManager = GameManager.instance.localizationManager;
            localizationManager.AddSource("en-US", m_Locale);
            localizationManager.AddSource("en-US", m_LocaleShopping);
            localizationManager.AddSource("en-US", m_LocaleLeisure);

            updateSystem.UpdateAt<InfoPanelUISystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<SmallCityJobsUISystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<SmallCityLeisureUISystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<SmallCityShoppingUISystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<LifePathEventSenderSystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<GlobalParametersSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<SmallCitySystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<ModInfoSystem>(SystemUpdatePhase.UIUpdate);
            if (m_Setting.VillageProgression) {
                updateSystem.UpdateBefore<SmallCityMilestoneSystem, PrefabInitializeSystem>(SystemUpdatePhase.PrefabUpdate);
                updateSystem.UpdateAfter<SmallCityMilestoneRequirementsSystem, PrefabInitializeSystem>(SystemUpdatePhase.PrefabUpdate);
            }
            //updateSystem.UpdateAt<CitizenTravelDebugSystem>(SystemUpdatePhase.GameSimulation);

            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.CitizenFindJobSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.FindJobSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.ApplyToSchoolSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.WorkerSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.CitizenBehaviorSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.LeisureSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.CitizenTravelPurposeSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.ResourceBuyerSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.DeathCheckSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.BuildingUpkeepSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.PayWageSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.PropertyRenterSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.UtilityFeeSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.TaxSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.DeliveryTruckAISystem.Actions>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.DeliveryTruckAISystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Buildings.ResourcesInitializeSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Citizens.CompanyInitializeSystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.BuyingCompanySystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.ProcessingCompanySystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.ExtractorCompanySystem>().Enabled = false;


            updateSystem.UpdateAt<CitizenFindJobSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<FindJobSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<ApplyToSchoolSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<WorkerSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<CitizenBehaviorSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<LeisureSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<CitizenTravelPurposeSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<ResourceBuyerSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<DeathCheckSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<BuildingUpkeepSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<PayWageSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<PropertyRenterSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<UtilityFeeSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<TaxSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<DeliveryTruckAISystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<DeliveryTruckAISystem.Actions>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<BuyingCompanySystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<ProcessingCompanySystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<ExtractorCompanySystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<ResourcesInitializeSystem>(SystemUpdatePhase.Modification5);
            updateSystem.UpdateAt<BitulaMod.Override.CompanyInitializeSystem>(SystemUpdatePhase.Modification5);
        }

        public void OnDispose() {
            log.Info(nameof(OnDispose));

            var localizationManager = GameManager.instance.localizationManager;

            if (m_Locale != null) {
                localizationManager.RemoveSource("en-US", m_Locale);
                m_Locale = null;
            }

            if (m_LocaleShopping != null) {
                localizationManager.RemoveSource("en-US", m_LocaleShopping);
                m_LocaleShopping = null;
            }

            if (m_LocaleLeisure != null) {
                localizationManager.RemoveSource("en-US", m_LocaleLeisure);
                m_LocaleLeisure = null;
            }

            if (m_Setting != null) {
                m_Setting.UnregisterInOptionsUI();
                m_Setting = null;
            }

            Settings = null;
            HarmonyPatcher.UnpatchAll();
        }

    }
}

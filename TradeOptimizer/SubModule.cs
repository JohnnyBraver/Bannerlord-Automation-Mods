using Bannerlord.UIExtenderEx;
using SettlementAutomationCore;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace TradeOptimizer
{
    public class SubModule : MBSubModuleBase
    {
        private static UIExtender? _uiExtender;
        private static bool _uiExtenderInitialized = false;
        internal static string Version { get; private set; } = "vUnknown";

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();

            var assemblyVersion = typeof(SubModule).Assembly.GetName().Version;
            Version = $"v{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}";
            try
            {
                TradingEngine.WriteLog($"[SubModule] Loaded Trade Optimizer {Version}");
            }
            catch { }
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (!_uiExtenderInitialized)
            {
                _uiExtenderInitialized = true;
                _uiExtender = UIExtender.Create("TradeOptimizer");
                _uiExtender.Register(typeof(SubModule).Assembly);
                _uiExtender.Enable();
            }
        }
        private static TradeOptimizerProvider? _provider;

        protected override void OnGameStart(Game game, IGameStarter gameStarter)
        {
            base.OnGameStart(game, gameStarter);
            if (game.GameType is Campaign)
            {
                UnregisterAutomationHooks();
                PricingService.ClearCache();

                _provider = new TradeOptimizerProvider();
                AutomationRegistry.RegisterFreeTradeAnalyzer(_provider);
                AutomationRegistry.RegisterReportProvider(_provider);
            }
        }

        public override void OnGameEnd(Game game)
        {
            base.OnGameEnd(game);
            UnregisterAutomationHooks();
            PricingService.ClearCache();
        }

        private static void UnregisterAutomationHooks()
        {
            if (_provider != null)
            {
                AutomationRegistry.UnregisterFreeTradeAnalyzer(_provider);
                AutomationRegistry.UnregisterReportProvider(_provider);
                _provider = null;
            }
        }
    }
}

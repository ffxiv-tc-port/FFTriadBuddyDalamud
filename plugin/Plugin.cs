using Dalamud;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using MgAl2O4.Utils;
using System;
using System.Linq;

namespace TriadBuddyPlugin
{
    public class Plugin : IDalamudPlugin
    {
        public string Name => "Triad Buddy";

        private readonly WindowSystem windowSystem = new("TriadBuddy");

        private readonly PluginWindowStatus statusWindow;
        private readonly CommandInfo statusCommand;

        private readonly UIReaderTriadGame uiReaderGame;
        private readonly UIReaderTriadPrep uiReaderPrep;
        private readonly UIReaderTriadCardList uiReaderCardList;
        private readonly UIReaderTriadDeckEdit uiReaderDeckEdit;
        private readonly UIReaderTriadTournamentDeck uiReaderTournamentDeck;
        private readonly StatTracker statTracker;
        private readonly GameDataLoader dataLoader;
        private readonly UIReaderScheduler uiReaderScheduler;
        private readonly PluginOverlays overlays;
        private readonly Localization locManager;
        private bool tournamentGroupsRestored = false;

        public static Localization? CurrentLocManager;
        private string[] supportedLangCodes = { "de", "en", "es", "fr", "ja", "ko", "zh", "tw" };

        [PluginService] internal static IDalamudPluginInterface pluginInterface { get; private set; } = null!;

        public Plugin()
        {
            pluginInterface.Create<Service>();
#if DEBUG
            MgAl2O4.Utils.Logger.logger = Service.logger;
#endif // DEBUG

            Service.plugin = this;
            Service.pluginInterface = pluginInterface;
            Service.pluginConfig = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

            // prep utils
            var myAssemblyName = GetType().Assembly.GetName().Name;
            locManager = new Localization($"{myAssemblyName}.assets.loc.", "", true);            // res stream format: TriadBuddy.assets.loc.en.json
            locManager.SetupWithLangCode(pluginInterface.UiLanguage);
            CurrentLocManager = locManager;

            dataLoader = new GameDataLoader();
            dataLoader.StartAsyncWork();

            SolverUtils.CreateSolvers();
            if (Service.pluginConfig != null && Service.pluginConfig.CanUseProfileReader && SolverUtils.solverPreGameDecks != null)
            {
                SolverUtils.solverPreGameDecks.profileGS = new UnsafeReaderProfileGS();
            }

            statTracker = new StatTracker();

            // prep data scrapers
            uiReaderGame = new UIReaderTriadGame();
            uiReaderGame.OnUIStateChanged += (state) =>
            {
                if (state != null) { SolverUtils.solverGame?.UpdateGame(state); }
                else if (!uiReaderGame.IsVisible) { SolverUtils.solverGame?.DiscardPendingSolve(); }
            };
            uiReaderGame.OnAddonClosed += () => SolverUtils.solverGame?.OnMatchWindowClosed();
            if (SolverUtils.solverGame != null)
            {
                SolverUtils.solverGame.OnLocalPlayerSideDetected += (isRed) => uiReaderGame.forcedLocalIsRed = isRed;
                SolverUtils.solverGame.OnNewMatchStarted += () => uiReaderGame.ResetSideDetectionForNewMatch();
                SolverUtils.solverGame.OnSideDetectionReliabilityChanged += (reliable) => uiReaderGame.sideDetectionReliable = reliable;
            }

            uiReaderPrep = new UIReaderTriadPrep();
            uiReaderPrep.shouldScanDeckData = (SolverUtils.solverPreGameDecks?.profileGS == null) || SolverUtils.solverPreGameDecks.profileGS.HasErrors;
            uiReaderPrep.OnUIStateChanged += (state) => SolverUtils.solverPreGameDecks?.UpdateDecks(state);

            uiReaderCardList = new UIReaderTriadCardList();
            uiReaderDeckEdit = new UIReaderTriadDeckEdit();

            uiReaderTournamentDeck = new UIReaderTriadTournamentDeck();
            uiReaderTournamentDeck.OnCandidatesChanged += () =>
            {
                var cardIds = uiReaderTournamentDeck.GetAllCandidateCardIds();
                Service.logger.Info($"[TournamentDeck] Candidates: [{string.Join(", ", cardIds)}]");
                SolverUtils.solverGame?.SetTournamentGroups(uiReaderTournamentDeck.groups, uiReaderTournamentDeck.ruleNames);
                SolverUtils.solverGame?.ComputeTournamentDeckSuggestion();

                if (Service.pluginConfig != null)
                {
                    Service.pluginConfig.TournamentGroups = uiReaderTournamentDeck.groups
                        .Select(g => g.Select(opt => opt.ToList()).ToList()).ToList();
                    Service.pluginConfig.TournamentRuleNames = uiReaderTournamentDeck.ruleNames.ToList();
                    Service.pluginConfig.Save();
                }
            };

            var uiReaderMatchResults = new UIReaderTriadResults();
            uiReaderMatchResults.OnUpdated += (state) => { if (SolverUtils.solverGame != null) { statTracker.OnMatchFinished(SolverUtils.solverGame, state); } };

            uiReaderScheduler = new UIReaderScheduler(Service.gameGui);
            uiReaderScheduler.AddObservedAddon(uiReaderGame);
            uiReaderScheduler.AddObservedAddon(uiReaderPrep.uiReaderMatchRequest);
            uiReaderScheduler.AddObservedAddon(uiReaderPrep.uiReaderDeckSelect);
            uiReaderScheduler.AddObservedAddon(uiReaderCardList);
            uiReaderScheduler.AddObservedAddon(uiReaderDeckEdit);
            uiReaderScheduler.AddObservedAddon(uiReaderTournamentDeck);
            uiReaderScheduler.AddObservedAddon(uiReaderMatchResults);

            var memReaderTriadFunc = new UnsafeReaderTriadCards();
            GameCardDB.Get().memReader = memReaderTriadFunc;
            GameNpcDB.Get().memReader = memReaderTriadFunc;

            uiReaderDeckEdit.unsafeDeck = new UnsafeReaderTriadDeck();

            // prep UI
            overlays = new PluginOverlays(uiReaderGame, uiReaderPrep);
            overlays.SetTournamentDeckReader(uiReaderTournamentDeck);
            statusWindow = new PluginWindowStatus(uiReaderGame, uiReaderPrep);
            windowSystem.AddWindow(statusWindow);

            var npcStatsWindow = new PluginWindowNpcStats(statTracker);
            var deckOptimizerWindow = new PluginWindowDeckOptimize(uiReaderDeckEdit);
            var deckEvalWindow = new PluginWindowDeckEval(uiReaderPrep, deckOptimizerWindow, npcStatsWindow);
            deckOptimizerWindow.OnConfigRequested += () => OnOpenConfig();
            windowSystem.AddWindow(deckEvalWindow);
            windowSystem.AddWindow(deckOptimizerWindow);
            windowSystem.AddWindow(npcStatsWindow);

            windowSystem.AddWindow(new PluginWindowCardInfo(uiReaderCardList));
            windowSystem.AddWindow(new PluginWindowCardSearch(uiReaderCardList, npcStatsWindow));
            windowSystem.AddWindow(new PluginWindowDeckSearch(uiReaderDeckEdit));

            // prep plugin hooks
            statusCommand = new(OnCommand) { HelpMessage = string.Format(Localization.Localize("Cmd_Status", "Show state of {0} plugin"), Name) };
            Service.commandManager.AddHandler("/triadbuddy", statusCommand);

            pluginInterface.LanguageChanged += OnLanguageChanged;
            pluginInterface.UiBuilder.Draw += OnDraw;
            pluginInterface.UiBuilder.OpenConfigUi += OnOpenConfig;
            pluginInterface.UiBuilder.OpenMainUi += () => OnCommand("", "");

            Service.framework.Update += Framework_Update;
        }

        private void OnLanguageChanged(string langCode)
        {
            // check if resource is available, will cause exception if trying to load empty json
            if (Array.Find(supportedLangCodes, x => x == langCode) != null)
            {
                locManager.SetupWithLangCode(langCode);
            }
            else
            {
                locManager.SetupWithFallbacks();
            }

            statusCommand.HelpMessage = string.Format(Localization.Localize("Cmd_Status", "Show state of {0} plugin"), Name);
        }

        public void Dispose()
        {
            Service.commandManager.RemoveHandler("/triadbuddy");
            Service.framework.Update -= Framework_Update;
            // 放開暫停並中止：暫停中的最佳化迴圈只有 SetPaused(false) 放得開，而放開它的框架更新已經退訂。
            SolverUtils.solverDeckOptimize?.AbortOptimizer(forUnload: true);
            SolverUtils.solverGame?.Dispose();

            // 遊戲結束時的卸載旁路不在框架更新裡、也不需要還原；其餘卸載由 Dalamud 排在框架執行緒上呼叫 Dispose。
            if (Service.framework.IsInFrameworkUpdateThread && !Service.framework.IsFrameworkUnloading)
            {
                try
                {
                    uiReaderDeckEdit.ResetHighlightsForUnload();
                }
                catch (Exception ex)
                {
                    Service.logger.Error(ex, "restoring deck edit card colors on unload failed");
                }
            }

            // RemoveAllWindows 只清單、不呼叫視窗的 Dispose（原生文字過濾器要在那裡釋放）。
            var windows = windowSystem.Windows.ToArray();
            windowSystem.RemoveAllWindows();
            foreach (var window in windows)
            {
                try
                {
                    (window as IDisposable)?.Dispose();
                }
                catch (Exception ex)
                {
                    Service.logger.Error(ex, $"disposing window {window.WindowName} failed");
                }
            }
        }

        private void OnCommand(string command, string args)
        {
            statusWindow.showConfigs = false;
            statusWindow.IsOpen = true;
        }

        private void OnDraw()
        {
            windowSystem.Draw();
            overlays.OnDraw();
        }

        private void OnOpenConfig()
        {
            statusWindow.showConfigs = true;
            statusWindow.IsOpen = true;
        }


        private void Framework_Update(IFramework framework)
        {
            try
            {
                if (dataLoader.IsDataReady)
                {
                    if (!tournamentGroupsRestored)
                    {
                        tournamentGroupsRestored = true;
                        var cfg = Service.pluginConfig;
                        if (cfg != null && cfg.TournamentGroups.Count == 3)
                        {
                            var groups = cfg.TournamentGroups.Select(g => g.Select(opt => opt.ToList()).ToList()).ToArray();
                            SolverUtils.solverGame?.SetTournamentGroups(groups, cfg.TournamentRuleNames);
                            SolverUtils.solverGame?.ComputeTournamentDeckSuggestion();
                            Service.logger.Info($"[TournamentDeck] Restored from config: rules=[{string.Join(", ", cfg.TournamentRuleNames)}]");
                        }
                    }

                    SolverUtils.solverGame?.OnFrameworkUpdate();

                    float deltaSeconds = (float)framework.UpdateDelta.TotalSeconds;
                    uiReaderScheduler.Update(deltaSeconds);
                }
            }
            catch (Exception ex)
            {
                Service.logger.Error(ex, "state update failed");
            }
        }
    }
}

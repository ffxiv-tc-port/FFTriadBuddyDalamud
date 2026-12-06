using FFTriadBuddy;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TriadBuddyPlugin
{
    public class SolverDeckOptimize
    {
        public TriadDeckOptimizer deckOptimizer = new();

        private bool pauseOptimizerForSolver = false;
        private bool pauseOptimizerForOptimizedEval = false;
        private bool pauseOptimizerForDeckEval = false;

        public void SolveOptimizedDeck(TriadDeck? deck, TriadNpc? npc, List<TriadGameModifier> regionMods, SolverUtils.SolveDeckDelegate callback)
        {
            if (npc == null || deck == null)
            {
                return;
            }

            var deckSolver = new TriadGameSolver();
            deckSolver.InitializeSimulation(npc.Rules, regionMods);

            var gameState = deckSolver.StartSimulation(deck, npc.Deck, ETriadGameState.InProgressBlue);
            var calcContext = new SolverUtils.DeckSolverContext() { solver = deckSolver, gameState = gameState, callback = callback };

            SetPauseForOptimizedDeck(true);

            Action<object?> solverAction = (ctxOb) =>
            {
                // 射後不理的工作：例外沒有人接，暫停一定要在 finally 放開，否則卡組最佳化永遠停住。
                try
                {
                    var ctx = ctxOb as SolverUtils.DeckSolverContext;
                    if (ctx != null && ctx.solver != null && ctx.gameState != null)
                    {
                        ctx.solver.FindNextMove(ctx.gameState, out _, out _, out var solverResult);
                        callback?.Invoke(solverResult);
                    }
                }
                catch (Exception ex)
                {
                    Service.logger.Error(ex, "[SolverDeckOptimize] optimized deck evaluation failed");
                }
                finally
                {
                    SetPauseForOptimizedDeck(false);
                }
            };

            new TaskFactory().StartNew(solverAction, calcContext);
        }

        // 契約：三個暫停旗標、SetPaused 與中止都在 pauseLock 內，框架執行緒與工作執行緒交錯時不會留下錯的暫停狀態。
        // 鎖內只改旗標與事件，不呼叫回呼、不做 I/O。卸載後不再暫停，暫停中的最佳化迴圈才放得開。
        private readonly object pauseLock = new();
        private bool unloading;

        public void SetPauseForGameSolver(bool wantsPause)
        {
            lock (pauseLock)
            {
                pauseOptimizerForSolver = wantsPause;
                UpdateDeckOptimizerPause();
            }
        }

        public void SetPauseForPreGameDecks(bool wantsPause)
        {
            lock (pauseLock)
            {
                pauseOptimizerForDeckEval = wantsPause;
                UpdateDeckOptimizerPause();
            }
        }

        private void SetPauseForOptimizedDeck(bool wantsPause)
        {
            lock (pauseLock)
            {
                pauseOptimizerForOptimizedEval = wantsPause;
                UpdateDeckOptimizerPause();
            }
        }

        // Stops a running optimization: aborts and releases the pause so the loop can see the abort.
        public void AbortOptimizer(bool forUnload)
        {
            lock (pauseLock)
            {
                if (forUnload)
                {
                    unloading = true;
                }

                deckOptimizer.AbortProcess();
                deckOptimizer.SetPaused(false);
            }
        }

        private void UpdateDeckOptimizerPause()
        {
            deckOptimizer.SetPaused(!unloading && (pauseOptimizerForSolver || pauseOptimizerForDeckEval || pauseOptimizerForOptimizedEval));
        }
    }
}
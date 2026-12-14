using FraudShield.Entities;
using FraudShield.Exceptions;
using FraudShield.Service;
using FraudShield.Util.Analytics;
using FraudShield.Util.Background;
using FraudShield.Util.Streaming;
using System.Diagnostics;

namespace FraudShield.Main
{
    public class Dashboard
    {
        private readonly FraudShieldService _service;
        private readonly TransactionQueue _transactionQueue;
        private readonly ScheduledSweep _scheduledSweep;
        private readonly AlertService _alertService;
        private readonly FraudAnalytics _analytics;

        public Dashboard(
            FraudShieldService service,
            TransactionQueue transactionQueue,
            ScheduledSweep? scheduledSweep = null,
            AlertService? alertService = null)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _transactionQueue = transactionQueue ?? throw new ArgumentNullException(nameof(transactionQueue));
            _scheduledSweep = scheduledSweep ?? new ScheduledSweep(_service);
            _alertService = alertService ?? _service.AlertService;
            _analytics = new FraudAnalytics();
        }

        // Display live dashboard snapshot
        public async Task DisplayDashboardAsync()
        {
            if (!Console.IsOutputRedirected)
            {
                try { Console.Clear(); } catch (IOException) { }
            }

            Console.WriteLine("========== FRAUDSHIELD LIVE DASHBOARD ==========");
            Console.WriteLine($"Snapshot Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

            // 1. Live Merchant Risk Snapshot (concurrent Task.WhenAll)
            Console.WriteLine("\n--- LIVE MERCHANT RISK SNAPSHOTS (Top 10 by Fraud/Volume) ---");
            List<MerchantRiskSnapshot> snapshots = await _service.GetAllMerchantRiskSnapshotsAsync();

            foreach (MerchantRiskSnapshot snapshot in snapshots
                .OrderByDescending(s => s.FraudCount)
                .ThenByDescending(s => s.TotalTransactions)
                .Take(10))
            {
                Console.WriteLine(
                    $"Merchant {snapshot.MerchantID,3} | Txns: {snapshot.TotalTransactions,5} | " +
                    $"Amount: {snapshot.TotalTransactionAmount,12:N2} | " +
                    $"Fraud: {snapshot.FraudCount,3} | Avg Risk: {snapshot.RiskScore,6:F2}");
            }

            // 2. Five most recently raised pending fraud flags with elapsed waiting time
            Console.WriteLine("\n--- FIVE MOST RECENT PENDING FRAUD FLAGS ---");
            List<FraudFlag> flags = _service.GetRecentPendingFlags();

            if (flags.Count == 0)
            {
                Console.WriteLine("No pending fraud flags.");
            }
            else
            {
                foreach (FraudFlag flag in flags)
                {
                    TimeSpan waitingTime = DateTime.Now - flag.FlaggedAt;
                    if (waitingTime < TimeSpan.Zero) waitingTime = TimeSpan.Zero;

                    Console.WriteLine(
                        $"Flag ID: {flag.FlagID,4} | Txn ID: {flag.TransactionID,5} | " +
                        $"Score: {flag.RiskScore,6:F2} | Pending: {waitingTime:hh\\:mm\\:ss} | " +
                        $"Reason: {flag.Reason}");
                }
            }

            // 3. Real-time pipeline metrics & background queues
            Console.WriteLine("\n--- REAL-TIME PIPELINE & ALERTS ---");
            Console.WriteLine($"Transactions Scored / Sec   : {_transactionQueue.ScoredThisSecond}");
            Console.WriteLine($"Total Pipeline Processed    : {_transactionQueue.TotalProcessed}");
            Console.WriteLine($"Last Decision Latency (ms)  : {_transactionQueue.LastDecisionTimeMilliseconds:F2}");
            Console.WriteLine($"Max Decision Latency (ms)   : {_transactionQueue.MaxDecisionTimeMilliseconds:F2}");
            Console.WriteLine($"Escalated Flags Queue       : {_scheduledSweep.SeniorAnalystQueueCount}");
            Console.WriteLine($"Auto-Blocked Cards (Session): {_alertService.AutoBlockedEventCount}");
            Console.WriteLine($"Auto-Block Cardholder Push  : {_alertService.CardholderNotificationCount}");
            Console.WriteLine($"Auto-Block Analyst Alerts   : {_alertService.AnalystAlertCount}");
            Console.WriteLine("=================================================");
        }

        // Live auto-refresh loop without blocking the background processing pipeline
        public async Task RunLiveAutoRefreshAsync(CancellationToken externalToken = default)
        {
            Console.WriteLine("Starting live dashboard (refreshes every 3 seconds). Press any key to return to menu...");

            while (!externalToken.IsCancellationRequested)
            {
                await DisplayDashboardAsync();

                if (Console.IsInputRedirected)
                {
                    break;
                }

                for (int i = 0; i < 30; i++)
                {
                    if (Console.KeyAvailable)
                    {
                        Console.ReadKey(intercept: true);
                        return;
                    }

                    await Task.Delay(100, externalToken);
                }
            }
        }

        // Approve or reject a pending fraud flag by ID
        public void ReviewPendingFlag()
        {
            Console.WriteLine("\n--- REVIEW PENDING FRAUD FLAG ---");
            Console.Write("Enter Flag ID: ");

            if (!int.TryParse(Console.ReadLine(), out int flagId) || flagId <= 0)
            {
                Console.WriteLine("Invalid Flag ID.");
                return;
            }

            Console.Write("Enter Analyst ID: ");
            if (!int.TryParse(Console.ReadLine(), out int analystId) || analystId <= 0)
            {
                Console.WriteLine("Invalid Analyst ID.");
                return;
            }

            Console.WriteLine("1. Approve (Confirm Fraud)");
            Console.WriteLine("2. Reject (Mark Legitimate)");
            Console.Write("Choose option: ");

            if (!int.TryParse(Console.ReadLine(), out int choice) || (choice != 1 && choice != 2))
            {
                Console.WriteLine("Invalid choice.");
                return;
            }

            bool approve = choice == 1;
            _service.ReviewFlag(flagId, approve, analystId);
            Console.WriteLine(approve
                ? $"Flag {flagId} approved (confirmed fraud)."
                : $"Flag {flagId} rejected (marked legitimate).");
        }

        // Load and process pending DB transactions through the bounded queue
        public async Task ProcessPendingTransactionsAsync(CancellationToken cancellationToken = default)
        {
            Console.WriteLine("\n--- PROCESS PENDING TRANSACTIONS ---");
            TransactionQueue.PendingTransactionBatch batch =
                await _transactionQueue.LoadPendingTransactionsBatchAsync(cancellationToken);

            if (batch.Count == 0)
            {
                Console.WriteLine("No pending transactions found in database.");
                return;
            }

            Console.WriteLine($"Queued {batch.Count} pending transactions. Processing...");
            await _transactionQueue.WaitForPendingBatchAsync(batch, cancellationToken);
            Console.WriteLine($"Processed {batch.Count} transactions (Max decision latency: {_transactionQueue.MaxDecisionTimeMilliseconds:F2} ms).");
        }

        // Concurrent database-backed merchant risk aggregation (up to 200 merchants via Task.WhenAll)
        public async Task<List<MerchantRiskSnapshot>> RunConcurrent200MerchantAggregationAsync(
            CancellationToken cancellationToken = default)
        {
            const int targetMerchantCount = 200;
            Console.WriteLine("\n--- CONCURRENT MERCHANT RISK AGGREGATION (SQL Server + Task.WhenAll) ---");

            Stopwatch stopwatch = Stopwatch.StartNew();
            List<MerchantRiskSnapshot> allSnapshots = await _service.GetAllMerchantRiskSnapshotsAsync(cancellationToken);
            List<MerchantRiskSnapshot> snapshots = allSnapshots.Take(targetMerchantCount).ToList();
            stopwatch.Stop();

            Console.WriteLine($"Target Merchants    : {targetMerchantCount}");
            Console.WriteLine($"Actual DB Merchants : {snapshots.Count}");
            Console.WriteLine($"Elapsed Time        : {stopwatch.Elapsed.TotalMilliseconds:F2} ms");

            if (snapshots.Count < targetMerchantCount)
            {
                Console.WriteLine(
                    $"Note: Database contains {snapshots.Count} merchant(s) (< {targetMerchantCount}); " +
                    "reporting actual SQL Server records without fabricating synthetic merchants.");
            }

            foreach (MerchantRiskSnapshot snapshot in snapshots
                .OrderByDescending(s => s.FraudCount)
                .ThenByDescending(s => s.TotalTransactions)
                .Take(10))
            {
                Console.WriteLine(
                    $"  Merchant {snapshot.MerchantID,3} | Txns: {snapshot.TotalTransactions,5} | " +
                    $"Amount: {snapshot.TotalTransactionAmount,12:N2} | " +
                    $"Fraud: {snapshot.FraudCount,3} | Avg Risk: {snapshot.RiskScore,6:F2}");
            }

            return snapshots;
        }

        // Interactive menu
        public async Task RunDashboardAsync(CancellationToken cancellationToken = default)
        {
            //await DisplayDashboardAsync();

            while (!cancellationToken.IsCancellationRequested)
            {
                Console.WriteLine("\n========== FRAUDSHIELD MENU ==========");
                Console.WriteLine("1. Live Dashboard (Auto-Refresh)");
                Console.WriteLine("2. Review Pending Flag by ID");
                Console.WriteLine("3. Process Pending DB Transactions");
                Console.WriteLine("4. Run Concurrent 200-Merchant Aggregation");
                Console.WriteLine("5. Detect Dormant Cards (90 Days)");
                Console.WriteLine("6. Exit Safely");
                Console.Write("Enter your choice: ");

                string? choice = Console.ReadLine();
                if (choice == null)
                {
                    break;
                }

                try
                {
                    switch (choice.Trim())
                    {
                        case "1":
                            await RunLiveAutoRefreshAsync(cancellationToken);
                            break;
                        case "2":
                            ReviewPendingFlag();
                            break;
                        case "3":
                            await ProcessPendingTransactionsAsync(cancellationToken);
                            break;
                        case "4":
                            await RunConcurrent200MerchantAggregationAsync(cancellationToken);
                            break;
                        case "5":
                            List<Card> dormant = _service.GetDormantCards(90);
                            Console.WriteLine($"Dormant cards (no transactions in 90 days): {dormant.Count}");
                            foreach (Card c in dormant.Take(10))
                            {
                                Console.WriteLine($"  CardID: {c.CardID} | {c.CardNumberMasked} | Status: {c.Status}");
                            }
                            break;
                        case "6":
                            Console.WriteLine("Shutting down FraudShield pipeline safely...");
                            return;
                        default:
                            Console.WriteLine("Invalid choice. Please enter 1 to 6.");
                            break;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (CardNotFoundException ex)
                {
                    Console.WriteLine($"Card Error: {ex.Message}");
                }
                catch (CardBlockedException ex)
                {
                    Console.WriteLine($"Blocked Card Error: {ex.Message}");
                }
                catch (ArgumentException ex)
                {
                    Console.WriteLine($"Validation Error: {ex.Message}");
                }
                catch (InvalidOperationException ex)
                {
                    Console.WriteLine($"Operation Error: {ex}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Unexpected Error: {ex.Message}");
                }
            }
        }
    }
}

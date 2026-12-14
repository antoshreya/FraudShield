
using FraudShield.Analytics;
using FraudShield.Background;
using FraudShield.Entities;
using FraudShield.Exceptions;
using FraudShield.Service;
using FraudShield.Streaming;
using System.Diagnostics;
using System.Globalization;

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
                try
                {
                    Console.Clear();
                }
                catch (IOException)
                {
                    // Continue displaying the dashboard.
                }
            }

            Console.WriteLine("========== FRAUDSHIELD LIVE DASHBOARD ==========");
            Console.WriteLine($"Snapshot Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

            // 1. Live Merchant Risk Snapshots
            Console.WriteLine("\n--- LIVE MERCHANT RISK SNAPSHOTS (Top 10 by Fraud/Volume) ---");

            try
            {
                List<MerchantRiskSnapshot> snapshots =
                    await _service.GetAllMerchantRiskSnapshotsAsync();

                if (snapshots.Count == 0)
                {
                    Console.WriteLine("No merchant snapshots returned.");
                }
                else
                {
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
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Failed to load merchant snapshots.");
                Console.WriteLine($"Error: {ex.Message}");
            }

            // 2. Five most recent pending fraud flags
            Console.WriteLine("\n--- FIVE MOST RECENT PENDING FRAUD FLAGS ---");

            try
            {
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

                        if (waitingTime < TimeSpan.Zero)
                        {
                            waitingTime = TimeSpan.Zero;
                        }

                        Console.WriteLine(
                            $"Flag ID: {flag.FlagID,4} | Txn ID: {flag.TransactionID,5} | " +
                            $"Score: {flag.RiskScore,6:F2} | Pending: {waitingTime:hh\\:mm\\:ss} | " +
                            $"Reason: {flag.Reason}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to load pending flags: {ex.Message}");
            }

            // 3. Real-time pipeline metrics
            Console.WriteLine("\n--- REAL-TIME PIPELINE & ALERTS ---");

            Console.WriteLine(
                $"Total Submitted             : {_transactionQueue.TotalSubmitted}");

            Console.WriteLine(
                $"Total Pipeline Processed    : {_transactionQueue.TotalProcessed}");

            Console.WriteLine(
                $"Transactions Scored / Sec   : {_transactionQueue.ScoredThisSecond}");

            Console.WriteLine(
                $"Total Failed                : {_transactionQueue.FailedCount}");

            Console.WriteLine(
                $"Last Decision Latency (ms)  : {_transactionQueue.LastDecisionTimeMilliseconds:F2}");

            Console.WriteLine(
                $"Max Decision Latency (ms)   : {_transactionQueue.MaxDecisionTimeMilliseconds:F2}");

            Console.WriteLine(
                $"Escalated Flags Queue       : {_scheduledSweep.SeniorAnalystQueueCount}");

            Console.WriteLine(
                $"Auto-Blocked Cards (Session): {_alertService.AutoBlockedEventCount}");

            Console.WriteLine(
                $"Auto-Block Cardholder Push  : {_alertService.CardholderNotificationCount}");

            Console.WriteLine(
                $"Auto-Block Analyst Alerts   : {_alertService.AnalystAlertCount}");

            Console.WriteLine("=================================================");
        }

        // Live auto-refresh loop
        public async Task RunLiveAutoRefreshAsync(
            CancellationToken externalToken = default)
        {
            Console.WriteLine(
                "Starting live dashboard (refreshes every 3 seconds). Press any key to return to menu...");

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

        // Display latest 20 flags and review a selected pending flag
        public void ReviewPendingFlag()
        {
            Console.WriteLine("\n--- FRAUD ANALYST REVIEW ---");

            List<FraudFlag> flags = _service.GetLatest20FraudFlags();

            if (flags.Count == 0)
            {
                Console.WriteLine("No fraud flags available.");
                return;
            }

            Console.WriteLine("\n========== LATEST 20 FRAUD FLAGS ==========");

            Console.WriteLine(
                $"{"Flag ID",-10} " +
                $"{"Txn ID",-10} " +
                $"{"Risk Score",-12} " +
                $"{"Flagged At",-27} " +
                $"{"Status",-12} " +
                "Reason");

            foreach (FraudFlag flag in flags)
            {
                Console.WriteLine(
                    $"{flag.FlagID,-10} " +
                    $"{flag.TransactionID,-10} " +
                    $"{flag.RiskScore,-12:F2} " +
                    $"{flag.FlaggedAt.ToString("yyyy-MM-dd HH:mm:ss.ffffff"),-27} " +
                    $"{flag.ReviewStatus,-12} " +
                    $"{flag.Reason}");
            }

            Console.Write("\nEnter Flag ID to review: ");

            if (!int.TryParse(Console.ReadLine(), out int flagId) || flagId <= 0)
            {
                Console.WriteLine("Invalid Flag ID.");
                return;
            }

            FraudFlag? selectedFlag = flags.FirstOrDefault(
                f => f.FlagID == flagId);

            if (selectedFlag == null)
            {
                Console.WriteLine("Flag ID not found in the latest 20 flags.");
                return;
            }

            if (!string.Equals(
                selectedFlag.ReviewStatus,
                "Pending",
                StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine(
                    $"This flag is already {selectedFlag.ReviewStatus}. It cannot be reviewed again.");
                return;
            }

            Console.WriteLine("\n========== SELECTED FLAG DETAILS ==========");
            Console.WriteLine($"Flag ID        : {selectedFlag.FlagID}");
            Console.WriteLine($"Transaction ID : {selectedFlag.TransactionID}");
            Console.WriteLine($"Risk Score     : {selectedFlag.RiskScore:F2}");
            Console.WriteLine($"Reason         : {selectedFlag.Reason}");
            Console.WriteLine($"Flagged At     : {selectedFlag.FlaggedAt:yyyy-MM-dd HH:mm:ss.ffffff}");
            Console.WriteLine($"Status         : {selectedFlag.ReviewStatus}");

            Console.Write("\nEnter Analyst ID: ");

            if (!int.TryParse(Console.ReadLine(), out int analystId) || analystId <= 0)
            {
                Console.WriteLine("Invalid Analyst ID.");
                return;
            }

            Console.WriteLine("\n1. Approve (Confirm Fraud)");
            Console.WriteLine("2. Reject (Mark Legitimate)");
            Console.Write("Choose option: ");

            if (!int.TryParse(Console.ReadLine(), out int choice) ||
                (choice != 1 && choice != 2))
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

        // NEW: Manually enter and evaluate a transaction
        public void EnterManualTransaction()
        {
            Console.WriteLine("\n========== MANUAL TRANSACTION ENTRY ==========");

            // Step 1: Display active cards
            List<Card> activeCards = _service.GetActiveCards();

            if (activeCards.Count == 0)
            {
                Console.WriteLine("No active cards available.");
                return;
            }

            Console.WriteLine("\n--- AVAILABLE ACTIVE CARDS ---");
            Console.WriteLine(
                $"{"Card ID",-10} {"Customer ID",-13} {"Masked Card Number",-22} {"Status"}");

            foreach (Card card in activeCards)
            {
                Console.WriteLine(
                    $"{card.CardID,-10} {card.CustomerID,-13} " +
                    $"{card.CardNumberMasked,-22} {card.Status}");
            }

            // Step 2: Select card
            Console.Write("\nEnter Card ID: ");

            if (!int.TryParse(Console.ReadLine(), out int cardId))
            {
                Console.WriteLine("Invalid Card ID.");
                return;
            }

            Card? selectedCard = activeCards.FirstOrDefault(
                c => c.CardID == cardId);

            if (selectedCard == null)
            {
                Console.WriteLine("Selected card is not in the active card list.");
                return;
            }

            // Step 3: Display merchants
            List<Merchant> merchants = _service.GetAllMerchants();

            if (merchants.Count == 0)
            {
                Console.WriteLine("No merchants available.");
                return;
            }

            Console.WriteLine("\n--- AVAILABLE MERCHANTS ---");
            Console.WriteLine(
                $"{"Merchant ID",-13} {"Merchant Name",-30} {"Category"}");

            foreach (Merchant merchant in merchants)
            {
                Console.WriteLine(
                    $"{merchant.MerchantID,-13} " +
                    $"{merchant.MerchantName,-30} " +
                    $"{merchant.Category}");
            }

            // Step 4: Select merchant
            Console.Write("\nEnter Merchant ID: ");

            if (!int.TryParse(Console.ReadLine(), out int merchantId))
            {
                Console.WriteLine("Invalid Merchant ID.");
                return;
            }

            Merchant? selectedMerchant = merchants.FirstOrDefault(
                m => m.MerchantID == merchantId);

            if (selectedMerchant == null)
            {
                Console.WriteLine("Selected merchant was not found.");
                return;
            }

            // Step 5: Enter transaction amount
            Console.Write("\nEnter Transaction Amount: ");

            string? amountInput = Console.ReadLine();

            if (!decimal.TryParse(
                amountInput,
                NumberStyles.Number,
                CultureInfo.CurrentCulture,
                out decimal amount) || amount <= 0)
            {
                Console.WriteLine("Invalid amount. Enter an amount greater than zero.");
                return;
            }

            // Step 6: Save transaction and obtain its ID
            int transactionId = _service.CreateManualTransaction(
                cardId,
                merchantId,
                amount,
                DateTime.Now);

            Console.WriteLine("\nTransaction successfully inserted into database.");
            Console.WriteLine($"Transaction ID : {transactionId}");
            Console.WriteLine($"Card ID        : {cardId}");
            Console.WriteLine($"Merchant       : {selectedMerchant.MerchantName}");
            Console.WriteLine($"Amount         : {amount:N2}");
            Console.WriteLine("Initial Status : Pending");

            // Step 7: Capture existing notification counts
            int previousCardholderCount =
                _alertService.CardholderNotifications.Count;

            int previousAnalystCount =
                _alertService.FraudAnalystQueue.Count;

            // Step 8: Reuse existing fraud risk evaluation
            Console.WriteLine("\n--- FRAUD RISK EVALUATION ---");

            decimal riskScore = _service.EvaluateRisk(transactionId);

            string finalStatus;

            if (riskScore >= ProcessingRules.HardBlockThreshold)
            {
                finalStatus = "Declined";
            }
            else if (riskScore >= ProcessingRules.GrayZoneThreshold)
            {
                finalStatus = "Flagged";
            }
            else
            {
                finalStatus = "Approved";
            }

            // Step 9: Display final result
            Console.WriteLine("\n========== TRANSACTION RESULT ==========");
            Console.WriteLine($"Transaction ID : {transactionId}");
            Console.WriteLine($"Risk Score     : {riskScore:F2}");
            Console.WriteLine($"Final Status   : {finalStatus}");

            if (finalStatus == "Declined")
            {
                Console.WriteLine("Card Status    : Blocked");
            }
            else
            {
                Console.WriteLine($"Card Status    : {selectedCard.Status}");
            }

            // Step 10: Display notifications for this transaction
            if (finalStatus == "Declined")
            {
                Console.WriteLine("\n--- AUTO-BLOCK NOTIFICATIONS ---");

                string[] cardholderMessages =
                    _alertService.CardholderNotifications
                        .ToArray()
                        .Skip(previousCardholderCount)
                        .Where(message => message.Contains(
                            $"Transaction {transactionId}.",
                            StringComparison.Ordinal))
                        .ToArray();

                string[] analystMessages =
                    _alertService.FraudAnalystQueue
                        .ToArray()
                        .Skip(previousAnalystCount)
                        .Where(message => message.Contains(
                            $"Transaction ID: {transactionId}",
                            StringComparison.Ordinal))
                        .ToArray();

                if (cardholderMessages.Length == 0 &&
                    analystMessages.Length == 0)
                {
                    Console.WriteLine(
                        "No new notification messages were added for this transaction.");
                }

                foreach (string message in cardholderMessages)
                {
                    Console.WriteLine(message);
                }

                foreach (string message in analystMessages)
                {
                    Console.WriteLine(message);
                }
            }
            else if (finalStatus == "Flagged")
            {
                Console.WriteLine(
                    "\nTransaction sent for fraud analyst review.");
            }
            else
            {
                Console.WriteLine(
                    "\nTransaction approved. No fraud alert was generated.");
            }

            Console.WriteLine("========================================");
        }

        // Load and process pending DB transactions
        public async Task ProcessPendingTransactionsAsync(
            CancellationToken cancellationToken = default)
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

            Console.WriteLine(
                $"Processed {batch.Count} transactions (Max decision latency: " +
                $"{_transactionQueue.MaxDecisionTimeMilliseconds:F2} ms).");
        }

        // Concurrent merchant risk aggregation
        public async Task<List<MerchantRiskSnapshot>> RunConcurrent200MerchantAggregationAsync(
            CancellationToken cancellationToken = default)
        {
            const int targetMerchantCount = 200;

            Console.WriteLine(
                "\n--- CONCURRENT MERCHANT RISK AGGREGATION (SQL Server + Task.WhenAll) ---");

            Stopwatch stopwatch = Stopwatch.StartNew();

            List<MerchantRiskSnapshot> allSnapshots =
                await _service.GetAllMerchantRiskSnapshotsAsync(cancellationToken);

            List<MerchantRiskSnapshot> snapshots =
                allSnapshots.Take(targetMerchantCount).ToList();

            stopwatch.Stop();

            Console.WriteLine($"Target Merchants    : {targetMerchantCount}");
            Console.WriteLine($"Actual DB Merchants : {snapshots.Count}");
            Console.WriteLine($"Elapsed Time        : {stopwatch.Elapsed.TotalMilliseconds:F2} ms");

            if (snapshots.Count < targetMerchantCount)
            {
                Console.WriteLine(
                    $"Note: Database contains {snapshots.Count} merchant(s) " +
                    $"(< {targetMerchantCount}); reporting actual SQL Server records.");
            }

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

            return snapshots;
        }

        // Interactive menu
        public async Task RunDashboardAsync(
            CancellationToken cancellationToken = default)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                Console.WriteLine("\n========== FRAUDSHIELD MENU ==========");
                Console.WriteLine("1. Live Dashboard (Auto-Refresh)");
                Console.WriteLine("2. Review Pending Flag by ID");
                Console.WriteLine("3. Process Pending DB Transactions");
                Console.WriteLine("4. Run Concurrent 200-Merchant Aggregation");
                Console.WriteLine("5. Detect Dormant Cards (90 Days)");
                Console.WriteLine("6. Enter Manual Transaction");
                Console.WriteLine("7. Exit Safely");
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

                            Console.WriteLine(
                                $"Dormant cards (no transactions in 90 days): {dormant.Count}");

                            foreach (Card c in dormant.Take(10))
                            {
                                Console.WriteLine(
                                    $"CardID: {c.CardID} | {c.CardNumberMasked} | Status: {c.Status}");
                            }
                            break;

                        case "6":
                            EnterManualTransaction();
                            break;

                        case "7":
                            Console.WriteLine("Shutting down FraudShield pipeline safely...");
                            return;

                        default:
                            Console.WriteLine("Invalid choice. Please enter 1 to 7.");
                            break;
                    }
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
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

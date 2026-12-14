
using FraudShield.Background;
using FraudShield.Entities;
using FraudShield.Service;
using FraudShield.Streaming;
using System.Diagnostics;

namespace FraudShield.Main
{
    public class MainModule
    {
        public static async Task RunAsync(string[] args)
        {
            Console.WriteLine("Starting FraudShield...");

            FraudShieldService service = new FraudShieldService();

            List<int> activeCardIds;
            List<int> merchantIds;

            // Connect to database
            try
            {
                service.VerifyDatabaseConnection();

                Console.WriteLine("Connected to FraudShieldDB successfully.");

                activeCardIds = service.GetActiveCardIds();
                merchantIds = service.GetInitialMerchantIds(10);
                Console.WriteLine($"Active Cards: {activeCardIds.Count}");
                Console.WriteLine($"Merchants: {merchantIds.Count}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Database connection failed: {ex.Message}");
                return;
            }

            if (activeCardIds.Count == 0 || merchantIds.Count == 0)
            {
                Console.WriteLine("No active cards or merchants found.");
                return;
            }

            // Performance testing
            if (args.Contains("--perf", StringComparer.OrdinalIgnoreCase))
            {
                await RunPerformanceTestModeAsync(service, activeCardIds, merchantIds);
                return;
            }

            // Create components
            using TransactionQueue queue = new TransactionQueue(service, 500);

            TransactionProducer producer = new TransactionProducer(queue);
            ScheduledSweep reviewSweep = new ScheduledSweep(service);

            using CancellationTokenSource cts = new CancellationTokenSource();

            // Start scheduled review
            reviewSweep.RunReviewSweepOnce();

            Task sweepTask = reviewSweep.StartReviewSweepAsync(cts.Token);

            // Start four workers
            Task workersTask = queue.RunWorkersAsync(4, cts.Token);

            // Start transaction producers
            Task producerTask = producer.StartMerchantProducersAsync(
                merchantIds,
                activeCardIds,
                interval: TimeSpan.FromMilliseconds(2500),
                cancellationToken: cts.Token,
                maxTransactionsPerMerchant: null,
                burstEveryN: 10,
                burstSize: 6,
                highRiskEveryN: 0,
                normalCardCooldown: TimeSpan.FromSeconds(70),
                triggerInitialHighRiskBurst: false
            );

            try
            {
                // Open dashboard
                Dashboard dashboard = new Dashboard(
                    service,
                    queue,
                    reviewSweep,
                    service.AlertService
                );

                await dashboard.RunDashboardAsync(cts.Token);
            }
            finally
            {
                // Stop background tasks
                cts.Cancel();
                queue.CompleteInput();

                try
                {
                    await Task.WhenAll(producerTask, workersTask, sweepTask);
                }
                catch (OperationCanceledException)
                {
                    // Expected during shutdown
                }

                Console.WriteLine("FraudShield stopped successfully.");
            }
        }

        // Performance test: 500 transactions per second for 30 seconds
        public static async Task RunPerformanceTestModeAsync(
            FraudShieldService service,
            IReadOnlyList<int> activeCardIds,
            IReadOnlyList<int> merchantIds,
            int targetTps = 500,
            int durationSeconds = 30,
            int workerCount = 4,
            int channelCapacity = 1000)
        {
            if (activeCardIds.Count == 0 || merchantIds.Count == 0)
            {
                Console.WriteLine("Performance test cannot start. Cards or merchants are missing.");
                return;
            }

            int batchSize = targetTps / 10;
            int totalTicks = durationSeconds * 10;

            using TransactionQueue queue = new TransactionQueue(service, channelCapacity);
            using CancellationTokenSource cts = new CancellationTokenSource();

            Task workersTask = queue.RunWorkersAsync(workerCount, cts.Token);

            Stopwatch stopwatch = Stopwatch.StartNew();

            try
            {
                for (int tick = 0; tick < totalTicks; tick++)
                {
                    for (int i = 0; i < batchSize; i++)
                    {
                        int index = tick * batchSize + i;

                        Transaction transaction = new Transaction
                        {
                            CardID = activeCardIds[index % activeCardIds.Count],
                            MerchantID = merchantIds[index % merchantIds.Count],
                            Amount = 250m,
                            OccurredAt = DateTime.Now,
                            Status = "Pending"
                        };

                        await queue.AddTransaction(transaction, cts.Token);
                    }

                    await Task.Delay(100, cts.Token);
                }
            }
            finally
            {
                queue.CompleteInput();
                await workersTask;
                stopwatch.Stop();
            }

            double duration = Math.Max(0.001, stopwatch.Elapsed.TotalSeconds);

            double actualTps = queue.TotalProcessed / duration;

            Console.WriteLine("\n========== PERFORMANCE TEST RESULTS ==========");
            Console.WriteLine($"Total Submitted       : {queue.TotalSubmitted}");
            Console.WriteLine($"Successfully Processed: {queue.TotalProcessed}");
            Console.WriteLine($"Failed Transactions   : {queue.FailedCount}");
            Console.WriteLine($"Duration               : {duration:F2} seconds");
            Console.WriteLine($"Actual Throughput      : {actualTps:F2} TPS");
            Console.WriteLine($"Average Latency        : {queue.LiveAverageDecisionTimeMilliseconds:F2} ms");
            Console.WriteLine($"Maximum Latency        : {queue.LiveMaxDecisionTimeMilliseconds:F2} ms");

            bool targetMet =
                actualTps >= targetTps &&
                queue.LiveMaxDecisionTimeMilliseconds < 2000 &&
                queue.FailedCount == 0;

            Console.WriteLine($"Performance Target Met : {targetMet}");
            Console.WriteLine("===============================================");
        }
    }
}

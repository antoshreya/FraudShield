using System.Collections.Concurrent;
using FraudShield.Entities;
using FraudShield.Service;

namespace FraudShield.Util.Background
{
    public class ScheduledSweep
    {
        private readonly FraudShieldService _service;
        private ConcurrentQueue<FraudFlag> _seniorAnalystQueue = new ConcurrentQueue<FraudFlag>();
        private readonly HashSet<int> _escalatedFlagIds = new HashSet<int>();
        private readonly object _lock = new object();
        private readonly TimeSpan _reviewSLA;
        private readonly TimeSpan _sweepInterval;

        public ScheduledSweep(
            FraudShieldService service,
            TimeSpan? reviewSla = null,
            TimeSpan? sweepInterval = null)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _reviewSLA = reviewSla ?? TimeSpan.FromMinutes(5);
            _sweepInterval = sweepInterval ?? TimeSpan.FromMinutes(1);
        }

        public int SeniorAnalystQueueCount
        {
            get
            {
                lock (_lock)
                {
                    return _seniorAnalystQueue.Count;
                }
            }
        }

        // Run the review sweep periodically using PeriodicTimer (default: every 1 minute)
        public async Task StartReviewSweepAsync(CancellationToken cancellationToken)
        {
            using PeriodicTimer timer = new PeriodicTimer(_sweepInterval);

            try
            {
                while (await timer.WaitForNextTickAsync(cancellationToken))
                {
                    try
                    {
                        RunReviewSweepOnce();
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        Console.WriteLine($"[Sweep Error] {ex.Message}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Graceful shutdown
            }
        }

        // Retrieve all pending flags, prune any flags that have since been Approved/Rejected,
        // and escalate overdue Pending flags once.
        public int RunReviewSweepOnce(DateTime? asOf = null)
        {
            List<FraudFlag> flags = _service.GetAllPendingFlags();
            DateTime currentTime = asOf ?? DateTime.Now;
            int escalatedNow = 0;

            HashSet<int> currentlyPendingIds = flags
                .Where(f => string.Equals(f.ReviewStatus, "Pending", StringComparison.OrdinalIgnoreCase))
                .Select(f => f.FlagID)
                .ToHashSet();

            lock (_lock)
            {
                // Exclude any previously escalated flag that is no longer Pending (e.g., Approved or Rejected)
                if (!_seniorAnalystQueue.IsEmpty)
                {
                    ConcurrentQueue<FraudFlag> filteredQueue = new ConcurrentQueue<FraudFlag>();
                    while (_seniorAnalystQueue.TryDequeue(out FraudFlag? existing))
                    {
                        if (currentlyPendingIds.Contains(existing.FlagID))
                        {
                            filteredQueue.Enqueue(existing);
                        }
                    }
                    _seniorAnalystQueue = filteredQueue;
                }

                foreach (FraudFlag flag in flags)
                {
                    if (!string.Equals(flag.ReviewStatus, "Pending", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    TimeSpan pendingTime = currentTime - flag.FlaggedAt;
                    if (pendingTime > _reviewSLA && _escalatedFlagIds.Add(flag.FlagID))
                    {
                        _seniorAnalystQueue.Enqueue(flag);
                        escalatedNow++;
                    }
                }
            }

            return escalatedNow;
        }

        public bool TryGetEscalatedFlag(out FraudFlag? flag)
        {
            lock (_lock)
            {
                return _seniorAnalystQueue.TryDequeue(out flag);
            }
        }

        public IReadOnlyCollection<FraudFlag> GetEscalatedFlagsSnapshot()
        {
            lock (_lock)
            {
                return _seniorAnalystQueue.ToArray();
            }
        }
    }
}

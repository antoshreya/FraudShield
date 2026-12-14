using FraudShield.Entities;
using FraudShield.Service;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;

namespace FraudShield.Util.Streaming
{
    public class TransactionQueue : IDisposable
    {
        private static readonly TimeSpan MaxRealtimeTimestampAge = TimeSpan.FromMinutes(5);

        private readonly Channel<Transaction> _channel;
        private readonly FraudShieldService _service;
        private readonly Timer _timer;
        private readonly object _latencyLock = new object();
        private readonly ConcurrentDictionary<int, byte> _historicalBackfillIds = new ConcurrentDictionary<int, byte>();
        private readonly ConcurrentDictionary<int, byte> _queuedPendingIds = new ConcurrentDictionary<int, byte>();
        private readonly ConcurrentDictionary<int, PendingBatchTracker> _pendingBatchTrackers =
            new ConcurrentDictionary<int, PendingBatchTracker>();
        private readonly ConcurrentDictionary<PendingBatchTracker, byte> _activeBatchTrackers =
            new ConcurrentDictionary<PendingBatchTracker, byte>();
        private readonly ConcurrentQueue<PendingTransactionBatch> _unclaimedBatches =
            new ConcurrentQueue<PendingTransactionBatch>();
        private readonly ConcurrentDictionary<CountWaiter, byte> _countWaiters =
            new ConcurrentDictionary<CountWaiter, byte>();

        private int _activeWorkers;
        private int _scoredThisSecond;
        private int _lastCompletedSecondCount;
        private long _totalSubmitted;
        private long _totalProcessed;
        private long _failedCount;
        private long _decisionCount;
        private double _totalDecisionTimeMilliseconds;
        private double _maxDecisionTimeMilliseconds;
        private double _lastDecisionTimeMilliseconds;
        private long _liveDecisionCount;
        private double _liveTotalDecisionTimeMilliseconds;
        private double _liveMaxDecisionTimeMilliseconds;
        private double _liveLastDecisionTimeMilliseconds;

        public sealed class PendingTransactionBatch
        {
            private readonly PendingBatchTracker _tracker;

            internal PendingTransactionBatch(int count, PendingBatchTracker tracker)
            {
                Count = count;
                _tracker = tracker;
            }

            public int Count { get; }

            public Task Completion => _tracker.Completion;

            public Task WaitAsync(CancellationToken cancellationToken = default)
            {
                return _tracker.WaitAsync(cancellationToken);
            }
        }

        internal sealed class PendingBatchTracker
        {
            private readonly Action<PendingBatchTracker> _onFinished;
            private readonly TaskCompletionSource _tcs =
                new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            private int _remaining = 1; // Sentinel representing active loading until loop finishes

            public PendingBatchTracker(Action<PendingBatchTracker> onFinished)
            {
                _onFinished = onFinished;
            }

            public Task Completion => _tcs.Task;

            public void IncrementPending()
            {
                Interlocked.Increment(ref _remaining);
            }

            public void MarkItemCompleted()
            {
                if (Interlocked.Decrement(ref _remaining) == 0)
                {
                    _onFinished(this);
                    _tcs.TrySetResult();
                }
            }

            public void Cancel()
            {
                _onFinished(this);
                _tcs.TrySetCanceled();
            }

            public Task WaitAsync(CancellationToken cancellationToken)
            {
                return cancellationToken.CanBeCanceled
                    ? _tcs.Task.WaitAsync(cancellationToken)
                    : _tcs.Task;
            }
        }

        private sealed class CountWaiter
        {
            private readonly TaskCompletionSource _tcs =
                new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            private int _remaining;

            public CountWaiter(int count)
            {
                _remaining = count;
            }

            public void OnItemProcessed()
            {
                if (Interlocked.Decrement(ref _remaining) == 0)
                {
                    _tcs.TrySetResult();
                }
            }

            public void Cancel()
            {
                _tcs.TrySetCanceled();
            }

            public Task WaitAsync(CancellationToken cancellationToken)
            {
                return cancellationToken.CanBeCanceled
                    ? _tcs.Task.WaitAsync(cancellationToken)
                    : _tcs.Task;
            }
        }

        public int ScoredThisSecond
        {
            get
            {
                int current = Interlocked.CompareExchange(ref _scoredThisSecond, 0, 0);
                return current > 0
                    ? current
                    : Interlocked.CompareExchange(ref _lastCompletedSecondCount, 0, 0);
            }
        }

        public long TotalSubmitted => Interlocked.Read(ref _totalSubmitted);

        public long TotalProcessed => Interlocked.Read(ref _totalProcessed);

        public long FailedCount => Interlocked.Read(ref _failedCount);

        public long LiveDecisionCount
        {
            get
            {
                lock (_latencyLock)
                {
                    return _liveDecisionCount;
                }
            }
        }

        public double AverageDecisionTimeMilliseconds
        {
            get
            {
                lock (_latencyLock)
                {
                    return _decisionCount > 0
                        ? _totalDecisionTimeMilliseconds / _decisionCount
                        : 0d;
                }
            }
        }

        public double MaxDecisionTimeMilliseconds
        {
            get
            {
                lock (_latencyLock)
                {
                    return _maxDecisionTimeMilliseconds;
                }
            }
        }

        public double LastDecisionTimeMilliseconds
        {
            get
            {
                lock (_latencyLock)
                {
                    return _lastDecisionTimeMilliseconds;
                }
            }
        }

        public double LiveAverageDecisionTimeMilliseconds
        {
            get
            {
                lock (_latencyLock)
                {
                    return _liveDecisionCount > 0
                        ? _liveTotalDecisionTimeMilliseconds / _liveDecisionCount
                        : 0d;
                }
            }
        }

        public double LiveMaxDecisionTimeMilliseconds
        {
            get
            {
                lock (_latencyLock)
                {
                    return _liveMaxDecisionTimeMilliseconds;
                }
            }
        }

        public double LiveLastDecisionTimeMilliseconds
        {
            get
            {
                lock (_latencyLock)
                {
                    return _liveLastDecisionTimeMilliseconds;
                }
            }
        }

        public TransactionQueue(FraudShieldService service, int capacity = 500)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _channel = Channel.CreateBounded<Transaction>(new BoundedChannelOptions(capacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = false,
                SingleWriter = false
            });

            _timer = new Timer(RotateSecondCounter, null, 1000, 1000);
        }

        private void RotateSecondCounter(object? state)
        {
            int count = Interlocked.Exchange(ref _scoredThisSecond, 0);
            Interlocked.Exchange(ref _lastCompletedSecondCount, count);
        }

        public async Task AddTransaction(
            Transaction transaction,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(transaction);
            await _channel.Writer.WriteAsync(transaction, cancellationToken);
            Interlocked.Increment(ref _totalSubmitted);
        }

        public async Task<Transaction> GetTransaction(
            CancellationToken cancellationToken = default)
        {
            return await _channel.Reader.ReadAsync(cancellationToken);
        }

        public void CompleteInput()
        {
            _channel.Writer.TryComplete();
        }

        // Load pending transactions from the database into the bounded channel without duplicates
        public async Task<int> LoadPendingTransactions(
            CancellationToken cancellationToken = default)
        {
            PendingTransactionBatch batch = await LoadPendingTransactionsBatchAsync(cancellationToken);
            if (batch.Count > 0)
            {
                _unclaimedBatches.Enqueue(batch);
            }

            return batch.Count;
        }

        // Load pending transactions and return a batch handle tracking completion of those specific IDs
        public async Task<PendingTransactionBatch> LoadPendingTransactionsBatchAsync(
            CancellationToken cancellationToken = default)
        {
            List<Transaction> transactions = _service.GetPendingTransactions();
            PendingBatchTracker tracker = new PendingBatchTracker(t => _activeBatchTrackers.TryRemove(t, out _));
            _activeBatchTrackers[tracker] = 0;
            int enqueued = 0;

            try
            {
                foreach (Transaction transaction in transactions)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (transaction.TransactionID <= 0 ||
                        !_queuedPendingIds.TryAdd(transaction.TransactionID, 0))
                    {
                        continue;
                    }

                    tracker.IncrementPending();
                    _pendingBatchTrackers[transaction.TransactionID] = tracker;
                    _historicalBackfillIds[transaction.TransactionID] = 0;

                    try
                    {
                        await AddTransaction(transaction, cancellationToken);
                        enqueued++;
                    }
                    catch
                    {
                        _historicalBackfillIds.TryRemove(transaction.TransactionID, out _);
                        _queuedPendingIds.TryRemove(transaction.TransactionID, out _);
                        if (_pendingBatchTrackers.TryRemove(transaction.TransactionID, out _))
                        {
                            tracker.MarkItemCompleted();
                        }

                        throw;
                    }
                }
            }
            finally
            {
                // Release the loading sentinel so the batch completes once all enqueued items finish
                tracker.MarkItemCompleted();
            }

            return new PendingTransactionBatch(enqueued, tracker);
        }

        // Wait for a previously loaded pending batch using the active continuous workers
        public async Task WaitForPendingBatchAsync(
            PendingTransactionBatch batch,
            CancellationToken cancellationToken = default,
            int fallbackWorkerCount = 4)
        {
            ArgumentNullException.ThrowIfNull(batch);

            if (batch.Count <= 0 || batch.Completion.IsCompleted)
            {
                await batch.WaitAsync(cancellationToken);
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();

            // When continuous workers are already running, they are the sole consumers
            if (Volatile.Read(ref _activeWorkers) > 0)
            {
                await batch.WaitAsync(cancellationToken);
                return;
            }

            // Standalone callers without RunWorkersAsync use scoped workers for this wait only
            using CancellationTokenSource workerCts =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task workersTask = RunWorkersAsync(fallbackWorkerCount, workerCts.Token);

            try
            {
                await batch.WaitAsync(cancellationToken);
            }
            finally
            {
                workerCts.Cancel();
                try
                {
                    await workersTask;
                }
                catch (OperationCanceledException)
                {
                    // Expected when scoped workers stop after batch completion
                }
            }
        }

        // Wait for queued transactions to finish processing without spawning competing consumers
        public Task ProcessTransactions(int count)
        {
            return ProcessTransactions(count, workerCount: 4, CancellationToken.None);
        }

        public async Task ProcessTransactions(
            int count,
            int workerCount,
            CancellationToken cancellationToken = default)
        {
            if (count <= 0)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (_unclaimedBatches.TryPeek(out PendingTransactionBatch? queuedBatch) &&
                queuedBatch.Count == count &&
                _unclaimedBatches.TryDequeue(out PendingTransactionBatch? dequeuedBatch))
            {
                await WaitForPendingBatchAsync(dequeuedBatch, cancellationToken, workerCount);
                return;
            }

            CountWaiter waiter = new CountWaiter(count);
            _countWaiters[waiter] = 0;

            try
            {
                if (Volatile.Read(ref _activeWorkers) > 0)
                {
                    await waiter.WaitAsync(cancellationToken);
                    return;
                }

                using CancellationTokenSource workerCts =
                    CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                Task workersTask = RunWorkersAsync(workerCount, workerCts.Token);

                try
                {
                    await waiter.WaitAsync(cancellationToken);
                }
                finally
                {
                    workerCts.Cancel();
                    try
                    {
                        await workersTask;
                    }
                    catch (OperationCanceledException)
                    {
                        // Expected when scoped workers stop
                    }
                }
            }
            finally
            {
                _countWaiters.TryRemove(waiter, out _);
            }
        }

        // Continuous consumer workers for live streaming until cancelled or completed
        public async Task RunWorkersAsync(
            int workerCount,
            CancellationToken cancellationToken)
        {
            int count = Math.Max(1, workerCount);
            Interlocked.Add(ref _activeWorkers, count);

            try
            {
                Task[] workers = new Task[count];

                for (int w = 0; w < workers.Length; w++)
                {
                    workers[w] = Task.Run(async () =>
                    {
                        try
                        {
                            await foreach (Transaction transaction in _channel.Reader.ReadAllAsync(cancellationToken))
                            {
                                try
                                {
                                    ProcessSingleTransaction(transaction);
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"[Worker Error] {ex.Message}");
                                }
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            // Graceful worker exit
                        }
                    }, cancellationToken);
                }

                await Task.WhenAll(workers);
            }
            finally
            {
                if (Interlocked.Add(ref _activeWorkers, -count) == 0)
                {
                    CancelUnfinishedWaitersOnWorkerStop();
                }
            }
        }

        public static double CalculateDecisionLatencyMs(
            DateTime occurredAt,
            DateTime decisionTimestamp,
            TimeSpan processingElapsed,
            bool isHistoricalBackfill = false)
        {
            double fallbackMs = Math.Max(0d, processingElapsed.TotalMilliseconds);

            if (isHistoricalBackfill ||
                occurredAt == default ||
                occurredAt == DateTime.MinValue ||
                occurredAt == DateTime.MaxValue ||
                occurredAt.Year < 2000)
            {
                return fallbackMs;
            }

            DateTime normalizedDecision = occurredAt.Kind == DateTimeKind.Utc
                ? (decisionTimestamp.Kind == DateTimeKind.Utc ? decisionTimestamp : decisionTimestamp.ToUniversalTime())
                : (decisionTimestamp.Kind == DateTimeKind.Utc ? decisionTimestamp.ToLocalTime() : decisionTimestamp);

            if (occurredAt > normalizedDecision)
            {
                return fallbackMs;
            }

            TimeSpan endToEnd = normalizedDecision - occurredAt;
            if (endToEnd > MaxRealtimeTimestampAge)
            {
                // Pre-existing historical DB row (e.g., seeded days/weeks earlier)
                return fallbackMs;
            }

            return Math.Max(endToEnd.TotalMilliseconds, fallbackMs);
        }

        private static bool IsHistoricalLatencyTimestamp(
            DateTime occurredAt,
            DateTime decisionTimestamp,
            bool isHistoricalBackfill)
        {
            if (isHistoricalBackfill ||
                occurredAt == default ||
                occurredAt == DateTime.MinValue ||
                occurredAt == DateTime.MaxValue ||
                occurredAt.Year < 2000)
            {
                return true;
            }

            DateTime normalizedDecision = occurredAt.Kind == DateTimeKind.Utc
                ? (decisionTimestamp.Kind == DateTimeKind.Utc ? decisionTimestamp : decisionTimestamp.ToUniversalTime())
                : (decisionTimestamp.Kind == DateTimeKind.Utc ? decisionTimestamp.ToLocalTime() : decisionTimestamp);

            return occurredAt <= normalizedDecision &&
                   (normalizedDecision - occurredAt) > MaxRealtimeTimestampAge;
        }

        private void ProcessSingleTransaction(Transaction transaction)
        {
            int initialTransactionId = transaction.TransactionID;

            try
            {
                Stopwatch processingTimer = Stopwatch.StartNew();

                // Newly synthesized transactions (TransactionID == 0) are persisted via batch before evaluation
                if (transaction.TransactionID <= 0)
                {
                    int recorded = _service.RecordTransactionsBatch(new[] { transaction });
                    if (recorded == 0 || transaction.TransactionID <= 0)
                    {
                        // Card was already blocked; skip scoring
                        return;
                    }
                }

                bool isHistoricalBackfill = _historicalBackfillIds.TryRemove(transaction.TransactionID, out _);

                _service.EvaluateRisk(transaction.TransactionID);
                processingTimer.Stop();

                DateTime decisionTimestamp = transaction.OccurredAt.Kind == DateTimeKind.Utc
                    ? DateTime.UtcNow
                    : DateTime.Now;

                double decisionTimeMs = CalculateDecisionLatencyMs(
                    transaction.OccurredAt,
                    decisionTimestamp,
                    processingTimer.Elapsed,
                    isHistoricalBackfill);

                bool isHistoricalSample = IsHistoricalLatencyTimestamp(
                    transaction.OccurredAt,
                    decisionTimestamp,
                    isHistoricalBackfill);

                lock (_latencyLock)
                {
                    _decisionCount++;
                    _totalDecisionTimeMilliseconds += decisionTimeMs;
                    _lastDecisionTimeMilliseconds = decisionTimeMs;
                    if (decisionTimeMs > _maxDecisionTimeMilliseconds)
                    {
                        _maxDecisionTimeMilliseconds = decisionTimeMs;
                    }

                    if (!isHistoricalSample)
                    {
                        _liveDecisionCount++;
                        _liveTotalDecisionTimeMilliseconds += decisionTimeMs;
                        _liveLastDecisionTimeMilliseconds = decisionTimeMs;
                        if (decisionTimeMs > _liveMaxDecisionTimeMilliseconds)
                        {
                            _liveMaxDecisionTimeMilliseconds = decisionTimeMs;
                        }
                    }
                }

                Interlocked.Increment(ref _scoredThisSecond);
                Interlocked.Increment(ref _totalProcessed);
            }
            catch
            {
                Interlocked.Increment(ref _failedCount);
                throw;
            }
            finally
            {
                int effectiveTransactionId = transaction.TransactionID > 0
                    ? transaction.TransactionID
                    : initialTransactionId;

                if (effectiveTransactionId > 0)
                {
                    _historicalBackfillIds.TryRemove(effectiveTransactionId, out _);
                    _queuedPendingIds.TryRemove(effectiveTransactionId, out _);

                    if (_pendingBatchTrackers.TryRemove(effectiveTransactionId, out PendingBatchTracker? tracker))
                    {
                        tracker.MarkItemCompleted();
                    }
                }

                SignalCountWaiters();
            }
        }

        private void SignalCountWaiters()
        {
            if (_countWaiters.IsEmpty)
            {
                return;
            }

            foreach (CountWaiter waiter in _countWaiters.Keys)
            {
                waiter.OnItemProcessed();
            }
        }

        private void CancelUnfinishedWaitersOnWorkerStop()
        {
            foreach (PendingBatchTracker tracker in _activeBatchTrackers.Keys)
            {
                tracker.Cancel();
            }

            foreach (KeyValuePair<int, PendingBatchTracker> entry in _pendingBatchTrackers)
            {
                if (entry.Value.Completion.IsCanceled &&
                    _pendingBatchTrackers.TryRemove(entry.Key, out _))
                {
                    _historicalBackfillIds.TryRemove(entry.Key, out _);
                    _queuedPendingIds.TryRemove(entry.Key, out _);
                }
            }

            foreach (CountWaiter waiter in _countWaiters.Keys)
            {
                waiter.Cancel();
            }
        }

        public void Dispose()
        {
            _timer.Dispose();
            CancelUnfinishedWaitersOnWorkerStop();
        }
    }
}

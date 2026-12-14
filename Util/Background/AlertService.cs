using System.Collections.Concurrent;

namespace FraudShield.Util.Background
{
    public class AlertService
    {
        private int _autoBlockedEventCount;
        private int _cardholderNotificationCount;
        private int _analystAlertCount;
        private int _failedAlertCount;
        private readonly ConcurrentDictionary<(int CardId, int TransactionId), byte> _dispatchedBlockEvents =
            new ConcurrentDictionary<(int CardId, int TransactionId), byte>();

        public ConcurrentQueue<string> CardholderNotifications { get; } = new ConcurrentQueue<string>();
        public ConcurrentQueue<string> FraudAnalystQueue { get; } = new ConcurrentQueue<string>();

        public int AutoBlockedEventCount => Interlocked.CompareExchange(ref _autoBlockedEventCount, 0, 0);
        public int CardholderNotificationCount => Interlocked.CompareExchange(ref _cardholderNotificationCount, 0, 0);
        public int AnalystAlertCount => Interlocked.CompareExchange(ref _analystAlertCount, 0, 0);
        public int FailedAlertCount => Interlocked.CompareExchange(ref _failedAlertCount, 0, 0);

        public virtual Task NotifyCardholderAsync(
            int cardId,
            int transactionId,
            string reason)
        {
            string message =
                $"PUSH -> Cardholder (Card ID: {cardId}): Card auto-blocked on Transaction {transactionId}. Reason: {reason}";
            CardholderNotifications.Enqueue(message);
            return Task.CompletedTask;
        }

        public virtual Task NotifyFraudAnalystQueueAsync(
            int cardId,
            int transactionId,
            decimal riskScore,
            string reason)
        {
            string message =
                $"ANALYST QUEUE -> Card ID: {cardId} | Transaction ID: {transactionId} | Score: {riskScore} | Reason: {reason}";
            FraudAnalystQueue.Enqueue(message);
            return Task.CompletedTask;
        }

        // Concurrent fan-out triggered when a card is automatically blocked
        public async Task SendAutoBlockAlertsAsync(
            int cardId,
            int transactionId,
            decimal riskScore,
            string reason)
        {
            (int CardId, int TransactionId) eventKey = (cardId, transactionId);
            if (!_dispatchedBlockEvents.TryAdd(eventKey, 0))
            {
                return;
            }

            Task cardholderTask = Task.Run(async () =>
            {
                await NotifyCardholderAsync(cardId, transactionId, reason);
                Interlocked.Increment(ref _cardholderNotificationCount);
            });

            Task analystTask = Task.Run(async () =>
            {
                await NotifyFraudAnalystQueueAsync(cardId, transactionId, riskScore, reason);
                Interlocked.Increment(ref _analystAlertCount);
            });

            Task allAlertsTask = Task.WhenAll(cardholderTask, analystTask);

            try
            {
                await allAlertsTask;
                Interlocked.Increment(ref _autoBlockedEventCount);
            }
            catch
            {
                Interlocked.Increment(ref _failedAlertCount);
                _dispatchedBlockEvents.TryRemove(eventKey, out _);

                if (allAlertsTask.Exception != null)
                {
                    throw allAlertsTask.Exception.Flatten();
                }

                throw;
            }
        }
    }
}

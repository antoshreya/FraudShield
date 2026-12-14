using FraudShield.Entities;
using System.Collections.Concurrent;

namespace FraudShield.Util.Streaming
{
    public class TransactionProducer
    {
        private readonly TransactionQueue _queue;
        private readonly ConcurrentDictionary<int, DateTime> _lastNormalCardEmission =
            new ConcurrentDictionary<int, DateTime>();

        public TransactionProducer(TransactionQueue queue)
        {
            _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        }

        // Spawns one lightweight asynchronous producer task per simulated merchant.
        // Normal traffic respects a per-card cooldown so baseline cards remain below the
        // 5-transactions-per-5-minute velocity limit, while deliberate bursts and high-risk
        // spikes rotate across merchants to exercise flagging and auto-blocking.
        public async Task StartMerchantProducersAsync(
            IReadOnlyList<int> merchantIds,
            IReadOnlyList<int> cardIds,
            TimeSpan interval,
            CancellationToken cancellationToken,
            int? maxTransactionsPerMerchant = null,
            int burstEveryN = 10,
            int burstSize = 6,
            int highRiskEveryN = 0,
            TimeSpan? normalCardCooldown = null,
            bool triggerInitialHighRiskBurst = false)
        {
            if (merchantIds == null || merchantIds.Count == 0)
            {
                throw new ArgumentException("At least one merchant ID is required.", nameof(merchantIds));
            }

            if (cardIds == null || cardIds.Count == 0)
            {
                throw new ArgumentException("At least one card ID is required.", nameof(cardIds));
            }

            TimeSpan cooldown = normalCardCooldown ?? TimeSpan.Zero;
            int cardCursor = 0;
            int normalGlobalCount = 0;
            int burstCounter = 0;

            Task[] producers = merchantIds.Select((merchantId, idx) =>
                RunSingleMerchantProducerAsync(
                    merchantId,
                    cardIds,
                    idx,
                    interval,
                    maxTransactionsPerMerchant,
                    burstEveryN,
                    burstSize,
                    highRiskEveryN,
                    cooldown,
                    triggerInitialHighRiskBurst,
                    () => Interlocked.Increment(ref cardCursor),
                    () => Interlocked.Increment(ref normalGlobalCount),
                    () => Interlocked.Increment(ref burstCounter),
                    cancellationToken)
            ).ToArray();

            await Task.WhenAll(producers);
        }

        private async Task RunSingleMerchantProducerAsync(
            int merchantId,
            IReadOnlyList<int> cardIds,
            int producerIndex,
            TimeSpan interval,
            int? maxTransactions,
            int burstEveryN,
            int burstSize,
            int highRiskEveryN,
            TimeSpan normalCardCooldown,
            bool triggerInitialHighRiskBurst,
            Func<int> nextCardSlot,
            Func<int> nextNormalGlobal,
            Func<int> nextBurstTicket,
            CancellationToken cancellationToken)
        {
            int produced = 0;

            try
            {
                while (!cancellationToken.IsCancellationRequested &&
                       (!maxTransactions.HasValue || produced < maxTransactions.Value))
                {
                    int cardId = TryPickNormalCard(cardIds, nextCardSlot, normalCardCooldown);
                    int globalNormal = 0;

                    if (cardId > 0)
                    {
                        decimal normalAmount = Random.Shared.Next(200, 4500);

                        await _queue.AddTransaction(new Transaction
                        {
                            CardID = cardId,
                            MerchantID = merchantId,
                            Amount = normalAmount,
                            OccurredAt = DateTime.Now,
                            Status = "Pending"
                        }, cancellationToken);

                        produced++;
                        globalNormal = nextNormalGlobal();
                    }

                    // Trigger occasional velocity bursts globally across all merchant streams
                    if (burstEveryN > 0 && globalNormal > 0 && globalNormal % burstEveryN == 0 &&
                        (!maxTransactions.HasValue || produced < maxTransactions.Value))
                    {
                        int burstTicket = nextBurstTicket();
                        int burstCardId = cardIds[(burstTicket + producerIndex) % cardIds.Count];
                        bool triggerHighRisk =
                            (triggerInitialHighRiskBurst && burstTicket == 1) ||
                            (highRiskEveryN > 0 && burstTicket % highRiskEveryN == 0);

                        for (int b = 0; b < burstSize && !cancellationToken.IsCancellationRequested; b++)
                        {
                            if (maxTransactions.HasValue && produced >= maxTransactions.Value)
                            {
                                break;
                            }

                            decimal burstAmount = (triggerHighRisk && b == burstSize - 1)
                                ? Random.Shared.Next(25000, 60000)
                                : Random.Shared.Next(400, 4000);

                            await _queue.AddTransaction(new Transaction
                            {
                                CardID = burstCardId,
                                MerchantID = merchantId,
                                Amount = burstAmount,
                                OccurredAt = DateTime.Now,
                                Status = "Pending"
                            }, cancellationToken);

                            produced++;
                        }
                    }

                    if (interval > TimeSpan.Zero)
                    {
                        await Task.Delay(interval, cancellationToken);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Graceful producer stop
            }
        }

        private int TryPickNormalCard(
            IReadOnlyList<int> cardIds,
            Func<int> nextCardSlot,
            TimeSpan cooldown)
        {
            if (cooldown <= TimeSpan.Zero)
            {
                int slot = nextCardSlot();
                return cardIds[slot % cardIds.Count];
            }

            DateTime now = DateTime.UtcNow;
            for (int attempt = 0; attempt < cardIds.Count; attempt++)
            {
                int candidate = cardIds[nextCardSlot() % cardIds.Count];
                DateTime last = _lastNormalCardEmission.GetOrAdd(candidate, DateTime.MinValue);

                if (now - last >= cooldown &&
                    _lastNormalCardEmission.TryUpdate(candidate, now, last))
                {
                    return candidate;
                }
            }

            return 0;
        }
    }
}

using FraudShield.Entities;
using System.Collections.Concurrent;

namespace FraudShield.Util.Analytics
{
    public class FraudAnalytics
    {
        // 1. Get transactions by status
        public List<Transaction> GetTransactionsByStatus(
            List<Transaction>? transactions,
            string? status)
        {
            if (transactions == null || transactions.Count == 0 || string.IsNullOrWhiteSpace(status))
            {
                return new List<Transaction>();
            }

            return transactions
                .Where(t => string.Equals(t.Status, status, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        // 2. Count fraud flags by reason
        public Dictionary<string, int> GetFlagCountByReason(
            List<FraudFlag>? flags)
        {
            if (flags == null || flags.Count == 0)
            {
                return new Dictionary<string, int>();
            }

            return flags
                .GroupBy(f => f.Reason ?? string.Empty)
                .ToDictionary(
                    group => group.Key,
                    group => group.Count()
                );
        }

        // 3a. Find cards exceeding transaction limit using pre-aggregated counts
        public List<Card> GetCardsExceedingVelocity(
            List<Card>? cards,
            Dictionary<int, int>? transactionCounts,
            int maxPerWindow)
        {
            if (cards == null || cards.Count == 0 || transactionCounts == null || transactionCounts.Count == 0)
            {
                return new List<Card>();
            }

            List<Card> result = new List<Card>();
            foreach (Card card in cards)
            {
                if (transactionCounts.TryGetValue(card.CardID, out int count) && count > maxPerWindow)
                {
                    result.Add(card);
                }
            }

            return result;
        }

        // 3b. Find cards exceeding rolling velocity window directly from transaction timestamps
        public List<Card> GetCardsExceedingVelocity(
            List<Card>? cards,
            IEnumerable<Transaction>? recentTransactions,
            int maxPerWindow,
            TimeSpan window,
            DateTime? referenceTime = null)
        {
            if (cards == null || cards.Count == 0 || recentTransactions == null)
            {
                return new List<Card>();
            }

            DateTime end = referenceTime ?? DateTime.Now;
            DateTime start = end - window;

            Dictionary<int, int> windowCounts = recentTransactions
                .Where(t => t.OccurredAt >= start && t.OccurredAt <= end)
                .GroupBy(t => t.CardID)
                .ToDictionary(g => g.Key, g => g.Count());

            return GetCardsExceedingVelocity(cards, windowCounts, maxPerWindow);
        }

        // 4. Find top risk merchants in O(T + F + M log M)
        public List<MerchantRiskSnapshot> GetTopRiskMerchants(
            List<Merchant>? merchants,
            List<Transaction>? transactions,
            List<FraudFlag>? flags,
            int topN)
        {
            if (merchants == null || merchants.Count == 0 || topN <= 0)
            {
                return new List<MerchantRiskSnapshot>();
            }

            Dictionary<int, int> txnToMerchant = new Dictionary<int, int>();
            Dictionary<int, (int Count, decimal TotalAmount)> merchantTotals =
                new Dictionary<int, (int, decimal)>();

            if (transactions != null)
            {
                foreach (Transaction t in transactions)
                {
                    txnToMerchant[t.TransactionID] = t.MerchantID;

                    merchantTotals.TryGetValue(t.MerchantID, out var current);
                    merchantTotals[t.MerchantID] = (current.Count + 1, current.TotalAmount + t.Amount);
                }
            }

            Dictionary<int, (int FraudCount, decimal TotalScore)> merchantFlags =
                new Dictionary<int, (int, decimal)>();

            if (flags != null)
            {
                foreach (FraudFlag flag in flags)
                {
                    if (txnToMerchant.TryGetValue(flag.TransactionID, out int merchantId))
                    {
                        merchantFlags.TryGetValue(merchantId, out var current);
                        merchantFlags[merchantId] = (current.FraudCount + 1, current.TotalScore + flag.RiskScore);
                    }
                }
            }

            List<MerchantRiskSnapshot> snapshots = new List<MerchantRiskSnapshot>(merchants.Count);
            foreach (Merchant merchant in merchants)
            {
                merchantTotals.TryGetValue(merchant.MerchantID, out var totals);
                merchantFlags.TryGetValue(merchant.MerchantID, out var flagged);

                snapshots.Add(new MerchantRiskSnapshot
                {
                    MerchantID = merchant.MerchantID,
                    TotalTransactions = totals.Count,
                    TotalTransactionAmount = totals.TotalAmount,
                    FraudCount = flagged.FraudCount,
                    RiskScore = flagged.FraudCount > 0
                        ? Math.Round(flagged.TotalScore / flagged.FraudCount, 2)
                        : 0m
                });
            }

            return snapshots
                .OrderByDescending(m => m.FraudCount)
                .ThenByDescending(m => m.RiskScore)
                .Take(topN)
                .ToList();
        }

        // 5. Concurrent Merchant Risk Aggregation using Task.WhenAll
        public async Task<List<MerchantRiskSnapshot>> AggregateMerchantRiskConcurrentlyAsync(
            IEnumerable<int> merchantIds,
            Func<int, Task<MerchantRiskSnapshot>> snapshotProvider,
            Action<string>? logger = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(merchantIds);
            ArgumentNullException.ThrowIfNull(snapshotProvider);

            List<int> idList = merchantIds.ToList();
            if (idList.Count == 0)
            {
                return new List<MerchantRiskSnapshot>();
            }

            DateTime before = DateTime.UtcNow;
            logger?.Invoke($"[Concurrent Aggregation] Started for {idList.Count} merchants at {before:O}");

            ConcurrentBag<MerchantRiskSnapshot> bag = new ConcurrentBag<MerchantRiskSnapshot>();

            Task[] tasks = idList.Select(async merchantId =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                MerchantRiskSnapshot snapshot = await snapshotProvider(merchantId);
                bag.Add(snapshot);
            }).ToArray();

            await Task.WhenAll(tasks);

            DateTime after = DateTime.UtcNow;
            logger?.Invoke(
                $"[Concurrent Aggregation] Completed {bag.Count} merchants at {after:O} " +
                $"(Elapsed: {(after - before).TotalMilliseconds:F2} ms)");

            return bag.OrderBy(s => s.MerchantID).ToList();
        }
    }
}


using FraudShield.Background;
using FraudShield.Dao;
using FraudShield.Entities;
using FraudShield.Exceptions;
using System.Collections.Concurrent;

namespace FraudShield.Service
{
    public class ProcessingRules
    {
        public const int DefaultVelocityWindowMinutes = 5;
        public const int DefaultMaxTransactionsPerWindow = 5;
        public const decimal GrayZoneThreshold = 40m;
        public const decimal HardBlockThreshold = 80m;
        public const decimal AmountRuleWeight = 25m;
        public const decimal VelocityRuleWeight = 40m;

        private readonly List<RiskRule> _rules = new List<RiskRule>();

        public IReadOnlyList<RiskRule> Rules => _rules;

        public void AddRule(RiskRule rule)
        {
            ArgumentNullException.ThrowIfNull(rule);
            _rules.Add(rule);
        }

        public decimal EvaluateAmountRules(
            decimal amount,
            IEnumerable<decimal> activeThresholds)
        {
            decimal score = 0m;

            foreach (decimal threshold in activeThresholds)
            {
                if (amount > threshold)
                {
                    score += AmountRuleWeight;
                }
            }

            return score;
        }

        public decimal EvaluateInMemoryTransaction(
            Transaction transaction,
            int recentCountForCard,
            PaymentInstrument? instrument = null)
        {
            ArgumentNullException.ThrowIfNull(transaction);

            IEnumerable<decimal> activeThresholds = _rules
                .Where(r => r.Active)
                .Select(r => r.Threshold);

            decimal score = EvaluateAmountRules(
                transaction.Amount,
                activeThresholds);

            if (recentCountForCard > DefaultMaxTransactionsPerWindow)
            {
                score += VelocityRuleWeight;
            }

            if (instrument != null)
            {
                score += instrument.CalculateRiskWeight();
            }

            return Math.Min(score, 100m);
        }

        // Polymorphic risk scoring across mixed payment instruments
        public decimal CalculateTotalInstrumentRisk(
            IEnumerable<PaymentInstrument> instruments)
        {
            ArgumentNullException.ThrowIfNull(instruments);

            decimal total = 0m;

            foreach (PaymentInstrument instrument in instruments)
            {
                total += instrument.CalculateRiskWeight();
            }

            return total;
        }
    }

    public class FraudShieldService : IFraudShieldService
    {
        private readonly IFraudShieldDao dao;
        private readonly ProcessingRules processingRules;
        private readonly AlertService alertService;

        private readonly ConcurrentDictionary<int, object> _cardBlockLocks =
            new ConcurrentDictionary<int, object>();

        public AlertService AlertService => alertService;

        // Used by the real application
        public FraudShieldService()
            : this(new FraudShieldDao(), new AlertService(), new ProcessingRules())
        {
        }

        // Used by Moq unit tests and dependency injection
        public FraudShieldService(
            IFraudShieldDao dao,
            AlertService? alertService = null,
            ProcessingRules? processingRules = null)
        {
            this.dao = dao ?? throw new ArgumentNullException(nameof(dao));
            this.alertService = alertService ?? new AlertService();
            this.processingRules = processingRules ?? new ProcessingRules();
        }

        // Startup lookups
        public void VerifyDatabaseConnection()
        {
            dao.VerifyConnection();
        }

        public List<int> GetActiveCardIds()
        {
            return dao.GetActiveCardIds();
        }

        public List<int> GetInitialMerchantIds(int topCount = 10)
        {
            return dao.GetInitialMerchantIds(topCount);
        }

        // NEW: Get active card details for manual transaction entry
        public List<Card> GetActiveCards()
        {
            return dao.GetActiveCards();
        }

        // NEW: Get merchant details for manual transaction entry
        public List<Merchant> GetAllMerchants()
        {
            return dao.GetAllMerchants();
        }

        // NEW: Create a manual transaction and return its database ID
        public int CreateManualTransaction(
            int cardId,
            int merchantId,
            decimal amount,
            DateTime occurredAt)
        {
            if (amount <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(amount),
                    "Transaction amount must be greater than zero.");
            }

            string? status = dao.GetCardStatus(cardId);

            if (status == null)
            {
                throw new CardNotFoundException(
                    "Card not found. Card ID: " + cardId);
            }

            if (string.Equals(
                status,
                "Blocked",
                StringComparison.OrdinalIgnoreCase))
            {
                throw new CardBlockedException(
                    "Transaction rejected. This card is already blocked.");
            }

            return dao.InsertTransactionWithId(
                cardId,
                merchantId,
                amount,
                occurredAt);
        }

        // 1. Register card
        public void RegisterCard(Card card)
        {
            ArgumentNullException.ThrowIfNull(card);
            dao.InsertCard(card);
        }

        // 2. Block card
        public void BlockCard(int cardId, string reason)
        {
            bool updated = dao.UpdateCardStatus(cardId, "Blocked");

            if (!updated)
            {
                throw new CardNotFoundException(
                    "Card not found. Card ID: " + cardId
                );
            }
        }

        // 3. Unblock card
        public void UnblockCard(int cardId)
        {
            bool updated = dao.UpdateCardStatus(cardId, "Active");

            if (!updated)
            {
                throw new CardNotFoundException(
                    "Card not found. Card ID: " + cardId
                );
            }
        }

        // 4. Record transaction
        public void RecordTransaction(
            int cardId,
            int merchantId,
            decimal amount,
            DateTime occurredAt)
        {
            string? status = dao.GetCardStatus(cardId);

            if (status == null)
            {
                throw new CardNotFoundException(
                    "Card not found. Card ID: " + cardId
                );
            }

            if (string.Equals(status, "Blocked", StringComparison.OrdinalIgnoreCase))
            {
                throw new CardBlockedException(
                    "Transaction rejected. Card is blocked."
                );
            }

            dao.InsertTransaction(cardId, merchantId, amount, occurredAt);
        }

        // Batch-record buffered transactions
        public int RecordTransactionsBatch(IEnumerable<Transaction> transactions)
        {
            ArgumentNullException.ThrowIfNull(transactions);

            List<Transaction> validTransactions = new List<Transaction>();

            foreach (Transaction transaction in transactions)
            {
                string? status = dao.GetCardStatus(transaction.CardID);

                if (status == null)
                {
                    throw new CardNotFoundException(
                        "Card not found. Card ID: " + transaction.CardID
                    );
                }

                if (string.Equals(status, "Blocked", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                validTransactions.Add(transaction);
            }

            dao.InsertTransactionsBatch(validTransactions);

            return validTransactions.Count;
        }

        // 5. Evaluate transaction risk
        public decimal EvaluateRisk(int transactionId)
        {
            Transaction? transaction = dao.GetTransactionById(transactionId);

            if (transaction == null)
            {
                throw new InvalidOperationException(
                    "Transaction not found. ID: " + transactionId
                );
            }

            // Ensure each transaction is evaluated only once
            if (!string.IsNullOrWhiteSpace(transaction.Status) &&
                !string.Equals(transaction.Status, "Pending", StringComparison.OrdinalIgnoreCase))
            {
                return 0m;
            }

            List<decimal> thresholds = dao.GetActiveRiskRuleThresholds();

            decimal riskScore = processingRules.EvaluateAmountRules(
                transaction.Amount,
                thresholds
            );

            List<string> reasons = new List<string>();

            if (riskScore > 0)
            {
                reasons.Add("High transaction amount");
            }

            int transactionCount = dao.GetTransactionCountForCard(
                transaction.CardID,
                transaction.OccurredAt.AddMinutes(
                    -ProcessingRules.DefaultVelocityWindowMinutes),
                transaction.OccurredAt
            );

            if (transactionCount > ProcessingRules.DefaultMaxTransactionsPerWindow)
            {
                riskScore += ProcessingRules.VelocityRuleWeight;
                reasons.Add("Velocity limit exceeded");
            }

            decimal finalScore = Math.Min(riskScore, 100m);

            if (finalScore >= ProcessingRules.HardBlockThreshold)
            {
                string reason = reasons.Count > 0
                    ? string.Join("; ", reasons)
                    : "Hard risk threshold exceeded";

                bool shouldSendAlerts;

                object cardLock = _cardBlockLocks.GetOrAdd(
                    transaction.CardID,
                    _ => new object()
                );

                lock (cardLock)
                {
                    string? currentCardStatus = dao.GetCardStatus(transaction.CardID);

                    FlagTransaction(transactionId, finalScore, reason);

                    BlockCard(transaction.CardID, reason);

                    dao.UpdateTransactionStatus(transactionId, "Declined");

                    shouldSendAlerts = !string.Equals(
                        currentCardStatus,
                        "Blocked",
                        StringComparison.OrdinalIgnoreCase
                    );
                }

                // Avoid duplicate auto-block alerts
                if (shouldSendAlerts)
                {
                    try
                    {
                        alertService
                            .SendAutoBlockAlertsAsync(
                                transaction.CardID,
                                transactionId,
                                finalScore,
                                reason)
                            .GetAwaiter()
                            .GetResult();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(
                            $"[Alert Error] Card {transaction.CardID} blocked on Txn {transactionId}, alert fan-out failed: {ex.Message}");
                    }
                }
            }
            else if (finalScore >= ProcessingRules.GrayZoneThreshold)
            {
                string reason = reasons.Count > 0
                    ? string.Join("; ", reasons)
                    : "Suspicious risk score";

                FlagTransaction(transactionId, finalScore, reason);

                dao.UpdateTransactionStatus(transactionId, "Flagged");
            }
            else
            {
                dao.UpdateTransactionStatus(transactionId, "Approved");
            }

            return finalScore;
        }

        // 6. Flag transaction
        public void FlagTransaction(
            int transactionId,
            decimal score,
            string reason)
        {
            dao.InsertFraudFlag(transactionId, score, reason);
        }

        // 7. Review fraud flag
        public void ReviewFlag(
            int flagId,
            bool approve,
            int analystId)
        {
            if (analystId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(analystId),
                    "Analyst ID must be greater than zero."
                );
            }

            string status = approve ? "Approved" : "Rejected";

            bool updated = dao.UpdateFraudFlagStatus(flagId, status);

            if (!updated)
            {
                throw new InvalidOperationException(
                    "Fraud flag not found. Flag ID: " + flagId
                );
            }
        }

        // 8. Get one merchant risk snapshot
        public MerchantRiskSnapshot GetMerchantRiskSnapshot(int merchantId)
        {
            return dao.GetMerchantRiskSnapshot(merchantId);
        }

        // 9. Get all merchant risk snapshots
        public List<MerchantRiskSnapshot> GetAllMerchantRiskSnapshots()
        {
            return dao.GetAllMerchantRiskSnapshots();
        }

        // 9b. Get all merchant risk snapshots asynchronously
        public Task<List<MerchantRiskSnapshot>> GetAllMerchantRiskSnapshotsAsync(
            CancellationToken cancellationToken = default)
        {
            return dao.GetAllMerchantRiskSnapshotsAsync(cancellationToken);
        }

        // 10. Get recent pending fraud flags
        public List<FraudFlag> GetRecentPendingFlags()
        {
            return dao.GetRecentPendingFlags();
        }

        // 11. Get pending transactions
        public List<Transaction> GetPendingTransactions()
        {
            return dao.GetPendingTransactions();
        }

        public List<FraudFlag> GetLatest20FraudFlags()
        {
            return dao.GetLatest20FraudFlags();
        }

        // 12. Get dormant cards
        public List<Card> GetDormantCards(int days)
        {
            return dao.GetDormantCards(days);
        }

        // 13. Get all pending flags
        public List<FraudFlag> GetAllPendingFlags()
        {
            return dao.GetAllPendingFlags();
        }
    }
}

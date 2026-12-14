
using FraudShield.Background;
using FraudShield.Entities;

namespace FraudShield.Service
{
    public interface IFraudShieldService
    {
        AlertService AlertService { get; }

        void VerifyDatabaseConnection();

        List<int> GetActiveCardIds();

        List<int> GetInitialMerchantIds(int topCount = 10);

        List<Card> GetActiveCards();

        List<Merchant> GetAllMerchants();

        int CreateManualTransaction(
            int cardId,
            int merchantId,
            decimal amount,
            DateTime occurredAt);

        void RegisterCard(Card card);

        void BlockCard(int cardId, string reason);

        void UnblockCard(int cardId);

        void RecordTransaction(
            int cardId,
            int merchantId,
            decimal amount,
            DateTime occurredAt);

        int RecordTransactionsBatch(IEnumerable<Transaction> transactions);

        decimal EvaluateRisk(int transactionId);

        void FlagTransaction(int transactionId, decimal score, string reason);

        void ReviewFlag(int flagId, bool approve, int analystId);

        MerchantRiskSnapshot GetMerchantRiskSnapshot(int merchantId);

        List<MerchantRiskSnapshot> GetAllMerchantRiskSnapshots();

        Task<List<MerchantRiskSnapshot>> GetAllMerchantRiskSnapshotsAsync(
            CancellationToken cancellationToken = default);

        List<FraudFlag> GetRecentPendingFlags();

        List<Transaction> GetPendingTransactions();

        List<FraudFlag> GetLatest20FraudFlags();

        List<Card> GetDormantCards(int days);

        List<FraudFlag> GetAllPendingFlags();
    }
}

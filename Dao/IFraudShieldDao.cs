
using FraudShield.Entities;

namespace FraudShield.Dao
{
    public interface IFraudShieldDao
    {
        void VerifyConnection();

        List<int> GetActiveCardIds();

        List<int> GetInitialMerchantIds(int topCount = 10);

        List<Card> GetActiveCards();

        List<Merchant> GetAllMerchants();

        void InsertCard(Card card);

        string? GetCardStatus(int cardId);

        bool UpdateCardStatus(int cardId, string status);

        void InsertTransaction(
            int cardId,
            int merchantId,
            decimal amount,
            DateTime occurredAt);

        int InsertTransactionWithId(
            int cardId,
            int merchantId,
            decimal amount,
            DateTime occurredAt);

        void InsertTransactionsBatch(IEnumerable<Transaction> transactions);

        bool UpdateTransactionStatus(int transactionId, string status);

        Transaction? GetTransactionById(int transactionId);

        List<decimal> GetActiveRiskRuleThresholds();

        int GetTransactionCountForCard(
            int cardId,
            DateTime startTime,
            DateTime endTime);

        List<Card> GetDormantCards(int days);

        void InsertFraudFlag(
            int transactionId,
            decimal score,
            string reason);

        bool UpdateFraudFlagStatus(int flagId, string status);

        MerchantRiskSnapshot GetMerchantRiskSnapshot(int merchantId);

        Task<MerchantRiskSnapshot> GetMerchantRiskSnapshotAsync(
            int merchantId,
            CancellationToken cancellationToken = default);

        List<MerchantRiskSnapshot> GetAllMerchantRiskSnapshots();

        Task<List<MerchantRiskSnapshot>> GetAllMerchantRiskSnapshotsAsync(
            CancellationToken cancellationToken = default);

        Task<List<int>> GetAllMerchantIdsAsync(
            CancellationToken cancellationToken = default);

        List<FraudFlag> GetRecentPendingFlags();

        List<FraudFlag> GetLatest20FraudFlags();

        List<FraudFlag> GetAllPendingFlags();

        List<Transaction> GetPendingTransactions();
    }
}

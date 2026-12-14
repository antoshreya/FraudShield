
using FraudShield.Entities;
using FraudShield.Util;

namespace FraudShield.Dao
{
    public class FraudShieldDao : IFraudShieldDao
    {
        private readonly DBConnection _db;

        public FraudShieldDao()
            : this(new DBConnection())
        {
        }

        public FraudShieldDao(DBConnection dbConnection)
        {
            _db = dbConnection ?? throw new ArgumentNullException(nameof(dbConnection));
        }

        public virtual void VerifyConnection()
        {
            _db.TestConnection("Database connection failed.");
        }

        public virtual List<int> GetActiveCardIds()
        {
            const string query = "SELECT CardID FROM Card WHERE Status = 'Active' ORDER BY CardID";

            return _db.ExecuteReader(
                query,
                row => row.GetInt32("CardID"),
                "Failed to load active card IDs.");
        }

        public virtual List<int> GetInitialMerchantIds(int topCount = 10)
        {
            const string query = "SELECT TOP (@TopCount) MerchantID FROM Merchant ORDER BY MerchantID";

            return _db.ExecuteReader(
                query,
                row => row.GetInt32("MerchantID"),
                "Failed to load merchant IDs.",
                DbParam.Int("@TopCount", topCount));
        }

        // NEW: Get complete details of active cards
        public virtual List<Card> GetActiveCards()
        {
            const string query = @"
                SELECT CardID, CustomerID, CardNumberMasked, Status
                FROM Card
                WHERE Status = 'Active'
                ORDER BY CardID";

            return _db.ExecuteReader(
                query,
                row => new Card
                {
                    CardID = row.GetInt32("CardID"),
                    CustomerID = row.GetInt32("CustomerID"),
                    CardNumberMasked = row.GetString("CardNumberMasked"),
                    Status = row.GetString("Status")
                },
                "Failed to load active cards.");
        }

        // NEW: Get all merchant details
        public virtual List<Merchant> GetAllMerchants()
        {
            const string query = @"
                SELECT MerchantID, MerchantName, Category
                FROM Merchant
                ORDER BY MerchantID";

            return _db.ExecuteReader(
                query,
                row => new Merchant
                {
                    MerchantID = row.GetInt32("MerchantID"),
                    MerchantName = row.GetString("MerchantName"),
                    Category = row.GetString("Category")
                },
                "Failed to load merchants.");
        }

        // 1. Insert card
        public virtual void InsertCard(Card card)
        {
            const string query =
                "INSERT INTO Card (CustomerID, CardNumberMasked, Status) " +
                "VALUES (@CustomerID, @CardNumberMasked, @Status)";

            _db.ExecuteNonQuery(
                query,
                "Failed to insert card into database.",
                DbParam.Int("@CustomerID", card.CustomerID),
                DbParam.NVarChar("@CardNumberMasked", card.CardNumberMasked, 20),
                DbParam.NVarChar("@Status", card.Status, 20));
        }

        // 2. Get card status
        public virtual string? GetCardStatus(int cardId)
        {
            const string query = "SELECT Status FROM Card WHERE CardID = @CardID";

            object? result = _db.ExecuteScalar(
                query,
                "Failed to retrieve card status.",
                DbParam.Int("@CardID", cardId));

            return result == null || result == DBNull.Value
                ? null
                : result.ToString();
        }

        // 3. Update card status
        public virtual bool UpdateCardStatus(int cardId, string status)
        {
            const string query = "UPDATE Card SET Status = @Status WHERE CardID = @CardID";

            int affected = _db.ExecuteNonQuery(
                query,
                "Failed to update card status.",
                DbParam.NVarChar("@Status", status, 20),
                DbParam.Int("@CardID", cardId));

            return affected > 0;
        }

        // 4. Insert transaction
        public virtual void InsertTransaction(
            int cardId,
            int merchantId,
            decimal amount,
            DateTime occurredAt)
        {
            InsertTransactionWithId(cardId, merchantId, amount, occurredAt);
        }

        public virtual int InsertTransactionWithId(
            int cardId,
            int merchantId,
            decimal amount,
            DateTime occurredAt)
        {
            const string query =
                "INSERT INTO Transactiondb (CardID, MerchantID, Amount, OccurredAt, Status) " +
                "OUTPUT INSERTED.TransactionID " +
                "VALUES (@CardID, @MerchantID, @Amount, @OccurredAt, @Status)";

            object? insertedId = _db.ExecuteScalar(
                query,
                "Failed to record transaction.",
                DbParam.Int("@CardID", cardId),
                DbParam.Int("@MerchantID", merchantId),
                DbParam.Decimal("@Amount", amount, precision: 12, scale: 2),
                DbParam.DateTime2("@OccurredAt", occurredAt),
                DbParam.NVarChar("@Status", "Pending", 20));

            return Convert.ToInt32(insertedId);
        }

        // 5. Batch insert transactions
        public virtual void InsertTransactionsBatch(IEnumerable<Transaction> transactions)
        {
            List<Transaction> list = transactions.ToList();

            if (list.Count == 0)
            {
                return;
            }

            const int chunkSize = 200;

            _db.ExecuteInTransaction(session =>
            {
                for (int offset = 0; offset < list.Count; offset += chunkSize)
                {
                    List<Transaction> chunk = list.Skip(offset).Take(chunkSize).ToList();

                    List<string> valueClauses = new List<string>(chunk.Count);
                    List<DbParam> parameters = new List<DbParam>(chunk.Count * 5);

                    for (int i = 0; i < chunk.Count; i++)
                    {
                        Transaction t = chunk[i];

                        string pCard = $"@c{i}";
                        string pMerchant = $"@m{i}";
                        string pAmount = $"@a{i}";
                        string pOccurred = $"@o{i}";
                        string pStatus = $"@s{i}";

                        valueClauses.Add($"({pCard}, {pMerchant}, {pAmount}, {pOccurred}, {pStatus})");

                        parameters.Add(DbParam.Int(pCard, t.CardID));
                        parameters.Add(DbParam.Int(pMerchant, t.MerchantID));
                        parameters.Add(DbParam.Decimal(pAmount, t.Amount, precision: 12, scale: 2));
                        parameters.Add(DbParam.DateTime2(pOccurred, t.OccurredAt));

                        parameters.Add(DbParam.NVarChar(
                            pStatus,
                            string.IsNullOrWhiteSpace(t.Status) ? "Pending" : t.Status,
                            20));
                    }

                    string query =
                        "INSERT INTO Transactiondb (CardID, MerchantID, Amount, OccurredAt, Status) " +
                        "OUTPUT INSERTED.TransactionID VALUES " +
                        string.Join(", ", valueClauses);

                    List<int> insertedIds = session.ExecuteReader(
                        query,
                        row => row.GetInt32(0),
                        parameters);

                    for (int index = 0; index < insertedIds.Count && index < chunk.Count; index++)
                    {
                        chunk[index].TransactionID = insertedIds[index];
                    }
                }

                return true;
            }, "Batch transaction insert failed.");
        }

        // 6. Update transaction status
        public virtual bool UpdateTransactionStatus(int transactionId, string status)
        {
            const string query =
                "UPDATE Transactiondb SET Status = @Status WHERE TransactionID = @TransactionID";

            int affected = _db.ExecuteNonQuery(
                query,
                "Failed to update transaction status.",
                DbParam.NVarChar("@Status", status, 20),
                DbParam.BigInt("@TransactionID", transactionId));

            return affected > 0;
        }

        // 7. Get transaction
        public virtual Transaction? GetTransactionById(int transactionId)
        {
            const string query =
                "SELECT TransactionID, CardID, MerchantID, Amount, OccurredAt, Status " +
                "FROM Transactiondb WHERE TransactionID = @TransactionID";

            return _db.ExecuteReaderSingle(
                query,
                MapTransaction,
                "Failed to fetch transaction.",
                DbParam.BigInt("@TransactionID", transactionId));
        }

        // 8. Get active risk rule thresholds
        public virtual List<decimal> GetActiveRiskRuleThresholds()
        {
            const string query =
                "SELECT Threshold FROM RiskRule WHERE Active = 1 AND Threshold >= 500";

            return _db.ExecuteReader(
                query,
                row => row.GetDecimal("Threshold"),
                "Failed to load active risk rules.");
        }

        // 9. Get transaction count within rolling time window
        public virtual int GetTransactionCountForCard(
            int cardId,
            DateTime startTime,
            DateTime endTime)
        {
            const string query =
                "SELECT COUNT(*) FROM Transactiondb " +
                "WHERE CardID = @CardID " +
                "AND OccurredAt BETWEEN @StartTime AND @EndTime";

            object? count = _db.ExecuteScalar(
                query,
                "Failed to count rolling transactions for card.",
                DbParam.Int("@CardID", cardId),
                DbParam.DateTime2("@StartTime", startTime),
                DbParam.DateTime2("@EndTime", endTime));

            return Convert.ToInt32(count);
        }

        // 10. Get dormant cards
        public virtual List<Card> GetDormantCards(int days)
        {
            const string query = @"
                SELECT c.CardID, c.CustomerID, c.CardNumberMasked, c.Status
                FROM Card c
                LEFT JOIN Transactiondb t ON c.CardID = t.CardID
                GROUP BY c.CardID, c.CustomerID, c.CardNumberMasked, c.Status
                HAVING MAX(t.OccurredAt) IS NULL
                    OR MAX(t.OccurredAt) < DATEADD(DAY, -@Days, SYSDATETIME())";

            return _db.ExecuteReader(
                query,
                row => new Card
                {
                    CardID = row.GetInt32("CardID"),
                    CustomerID = row.GetInt32("CustomerID"),
                    CardNumberMasked = row.GetString("CardNumberMasked"),
                    Status = row.GetString("Status")
                },
                "Failed to query dormant cards.",
                DbParam.Int("@Days", days));
        }

        // 11. Insert fraud flag and update transaction status atomically
        public virtual void InsertFraudFlag(
            int transactionId,
            decimal score,
            string reason)
        {
            const string insertQuery = @"
                IF NOT EXISTS (
                    SELECT 1 FROM FraudFlag
                    WHERE TransactionID = @TransactionID
                )
                BEGIN
                    INSERT INTO FraudFlag
                    (TransactionID, RiskScore, Reason, FlaggedAt, ReviewStatus)
                    VALUES
                    (@TransactionID, @RiskScore, @Reason, @FlaggedAt, @ReviewStatus)
                END";

            const string updateTxnQuery = @"
                UPDATE Transactiondb
                SET Status = 'Flagged'
                WHERE TransactionID = @TransactionID AND Status = 'Pending'";

            string safeReason = reason.Length > 200
                ? reason.Substring(0, 200)
                : reason;

            _db.ExecuteInTransaction(session =>
            {
                session.ExecuteNonQuery(
                    insertQuery,
                    DbParam.BigInt("@TransactionID", transactionId),
                    DbParam.Decimal("@RiskScore", score, precision: 5, scale: 2),
                    DbParam.VarChar("@Reason", safeReason, 200),
                    DbParam.DateTime2("@FlaggedAt", DateTime.Now),
                    DbParam.NVarChar("@ReviewStatus", "Pending", 20));

                session.ExecuteNonQuery(
                    updateTxnQuery,
                    DbParam.BigInt("@TransactionID", transactionId));

                return true;
            }, "Failed to insert fraud flag atomically.");
        }

        // 12. Update fraud flag and linked transaction status atomically
        public virtual bool UpdateFraudFlagStatus(int flagId, string status)
        {
            const string updateFlagQuery =
                "UPDATE FraudFlag SET ReviewStatus = @Status WHERE FlagID = @FlagID";

            const string updateTxnQuery = @"
                UPDATE t
                SET t.Status = @TxnStatus
                FROM Transactiondb t
                INNER JOIN FraudFlag f ON t.TransactionID = f.TransactionID
                WHERE f.FlagID = @FlagID";

            string txnStatus = status == "Approved" ? "Declined" : "Approved";

            return _db.ExecuteInTransaction(session =>
            {
                int rows = session.ExecuteNonQuery(
                    updateFlagQuery,
                    DbParam.NVarChar("@Status", status, 20),
                    DbParam.Int("@FlagID", flagId));

                if (rows == 0)
                {
                    return false;
                }

                session.ExecuteNonQuery(
                    updateTxnQuery,
                    DbParam.NVarChar("@TxnStatus", txnStatus, 20),
                    DbParam.Int("@FlagID", flagId));

                return true;
            }, "Failed to update fraud flag status atomically.");
        }

        // 13. Get one merchant risk snapshot
        public virtual MerchantRiskSnapshot GetMerchantRiskSnapshot(int merchantId)
        {
            return GetMerchantRiskSnapshotAsync(merchantId).GetAwaiter().GetResult();
        }

        // 13b. Get one merchant risk snapshot asynchronously
        public virtual async Task<MerchantRiskSnapshot> GetMerchantRiskSnapshotAsync(
            int merchantId,
            CancellationToken cancellationToken = default)
        {
            const string query = @"
                WITH DedupFlags AS (
                    SELECT f.TransactionID, MAX(f.RiskScore) AS RiskScore
                    FROM FraudFlag f
                    INNER JOIN Transactiondb ft ON f.TransactionID = ft.TransactionID
                    WHERE ft.MerchantID = @MerchantID
                    GROUP BY f.TransactionID
                )
                SELECT
                    COUNT(t.TransactionID) AS TotalTransactions,
                    ISNULL(SUM(t.Amount), 0) AS TotalTransactionAmount,
                    COUNT(df.TransactionID) AS FraudCount,
                    ISNULL(AVG(df.RiskScore), 0) AS RiskScore
                FROM Transactiondb t
                LEFT JOIN DedupFlags df ON t.TransactionID = df.TransactionID
                WHERE t.MerchantID = @MerchantID";

            MerchantRiskSnapshot? snapshot = await _db.ExecuteReaderSingleAsync(
                query,
                row => new MerchantRiskSnapshot
                {
                    MerchantID = merchantId,
                    TotalTransactions = row.GetInt32("TotalTransactions"),
                    TotalTransactionAmount = row.GetDecimal("TotalTransactionAmount"),
                    FraudCount = row.GetInt32("FraudCount"),
                    RiskScore = row.GetDecimal("RiskScore")
                },
                "Failed to fetch merchant risk snapshot.",
                cancellationToken,
                DbParam.Int("@MerchantID", merchantId));

            return snapshot ?? new MerchantRiskSnapshot
            {
                MerchantID = merchantId
            };
        }

        // 14. Get all merchant risk snapshots
        public virtual List<MerchantRiskSnapshot> GetAllMerchantRiskSnapshots()
        {
            const string query = @"
                WITH DedupFlags AS (
                    SELECT TransactionID, MAX(RiskScore) AS RiskScore
                    FROM FraudFlag
                    GROUP BY TransactionID
                )
                SELECT
                    m.MerchantID,
                    COUNT(t.TransactionID) AS TotalTransactions,
                    ISNULL(SUM(t.Amount), 0) AS TotalTransactionAmount,
                    COUNT(df.TransactionID) AS FraudCount,
                    ISNULL(AVG(df.RiskScore), 0) AS RiskScore
                FROM Merchant m
                LEFT JOIN Transactiondb t ON m.MerchantID = t.MerchantID
                LEFT JOIN DedupFlags df ON t.TransactionID = df.TransactionID
                GROUP BY m.MerchantID
                ORDER BY m.MerchantID";

            return _db.ExecuteReader(
                query,
                row => new MerchantRiskSnapshot
                {
                    MerchantID = row.GetInt32("MerchantID"),
                    TotalTransactions = row.GetInt32("TotalTransactions"),
                    TotalTransactionAmount = row.GetDecimal("TotalTransactionAmount"),
                    FraudCount = row.GetInt32("FraudCount"),
                    RiskScore = row.GetDecimal("RiskScore")
                },
                "Failed to fetch merchant risk snapshots.");
        }

        // 14b. Get all merchant risk snapshots asynchronously
        public virtual async Task<List<MerchantRiskSnapshot>> GetAllMerchantRiskSnapshotsAsync(
            CancellationToken cancellationToken = default)
        {
            const string query = @"
                WITH DedupFlags AS (
                    SELECT TransactionID, MAX(RiskScore) AS RiskScore
                    FROM FraudFlag
                    GROUP BY TransactionID
                )
                SELECT
                    m.MerchantID,
                    COUNT(t.TransactionID) AS TotalTransactions,
                    ISNULL(SUM(t.Amount), 0) AS TotalTransactionAmount,
                    COUNT(df.TransactionID) AS FraudCount,
                    ISNULL(AVG(df.RiskScore), 0) AS RiskScore
                FROM Merchant m
                LEFT JOIN Transactiondb t ON m.MerchantID = t.MerchantID
                LEFT JOIN DedupFlags df ON t.TransactionID = df.TransactionID
                GROUP BY m.MerchantID
                ORDER BY m.MerchantID";

            return await _db.ExecuteReaderAsync(
                query,
                row => new MerchantRiskSnapshot
                {
                    MerchantID = row.GetInt32("MerchantID"),
                    TotalTransactions = row.GetInt32("TotalTransactions"),
                    TotalTransactionAmount = row.GetDecimal("TotalTransactionAmount"),
                    FraudCount = row.GetInt32("FraudCount"),
                    RiskScore = row.GetDecimal("RiskScore")
                },
                "Failed to fetch merchant risk snapshots.",
                cancellationToken);
        }

        // 15. Get all merchant IDs asynchronously
        public virtual async Task<List<int>> GetAllMerchantIdsAsync(
            CancellationToken cancellationToken = default)
        {
            const string query = "SELECT MerchantID FROM Merchant ORDER BY MerchantID";

            return await _db.ExecuteReaderAsync(
                query,
                row => row.GetInt32("MerchantID"),
                "Failed to load merchant IDs.",
                cancellationToken);
        }

        // 16. Get 5 most recent pending fraud flags
        public virtual List<FraudFlag> GetRecentPendingFlags()
        {
            const string query = @"
                SELECT TOP 5 FlagID, TransactionID, RiskScore,
                       Reason, FlaggedAt, ReviewStatus
                FROM FraudFlag
                WHERE ReviewStatus = 'Pending'
                ORDER BY FlaggedAt DESC, FlagID DESC";

            return QueryFraudFlags(query);
        }

        // 17. Get the specific original fraud flags (Flag IDs 13 to 22)
        public virtual List<FraudFlag> GetLatest20FraudFlags()
        {
            const string query = @"
                SELECT FlagID, TransactionID, RiskScore,
                       Reason, FlaggedAt, ReviewStatus
                FROM FraudFlag
                WHERE FlagID BETWEEN 13 AND 22
                ORDER BY FlagID ASC";

            return QueryFraudFlags(query);
        }

        // 18. Get all pending fraud flags for SLA sweep
        public virtual List<FraudFlag> GetAllPendingFlags()
        {
            const string query = @"
                SELECT FlagID, TransactionID, RiskScore,
                       Reason, FlaggedAt, ReviewStatus
                FROM FraudFlag
                WHERE ReviewStatus = 'Pending'
                ORDER BY FlaggedAt ASC";

            return QueryFraudFlags(query);
        }

        // 19. Get pending transactions
        public virtual List<Transaction> GetPendingTransactions()
        {
            const string query =
                "SELECT TransactionID, CardID, MerchantID, Amount, OccurredAt, Status " +
                "FROM Transactiondb WHERE Status = 'Pending' " +
                "ORDER BY TransactionID";

            return _db.ExecuteReader(
                query,
                MapTransaction,
                "Failed to query pending transactions.");
        }

        private List<FraudFlag> QueryFraudFlags(string query)
        {
            return _db.ExecuteReader(
                query,
                row => new FraudFlag
                {
                    FlagID = row.GetInt32("FlagID"),
                    TransactionID = row.GetInt32("TransactionID"),
                    RiskScore = row.GetDecimal("RiskScore"),
                    Reason = row.GetString("Reason"),
                    FlaggedAt = row.GetDateTime("FlaggedAt"),
                    ReviewStatus = row.GetString("ReviewStatus")
                },
                "Failed to query fraud flags.");
        }

        private static Transaction MapTransaction(DbRow row)
        {
            return new Transaction
            {
                TransactionID = row.GetInt32("TransactionID"),
                CardID = row.GetInt32("CardID"),
                MerchantID = row.GetInt32("MerchantID"),
                Amount = row.GetDecimal("Amount"),
                OccurredAt = row.GetDateTime("OccurredAt"),
                Status = row.GetString("Status")
            };
        }
    }
}

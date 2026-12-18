CREATE DATABASE FraudShieldDB
use FraudShieldDB
CREATE TABLE Customer
(
    CustomerID INT IDENTITY(1,1) PRIMARY KEY,
    FirstName NVARCHAR(50),
    LastName NVARCHAR(50),
    Email VARCHAR(100) UNIQUE
)


INSERT INTO Customer (FirstName, LastName, Email)
VALUES
('Arun', 'Kumar', 'arun@gmail.com'),
('Priya', 'Sharma', 'priya@gmail.com');

SELECT TransactionID, CardID, Status
FROM TransactionDB
WHERE Status = 'Pending'
ORDER BY TransactionID;


SELECT CardID, CustomerID, Status
FROM Card
ORDER BY CardID

--SELECT *
--FROM Card
--WHERE CardID = 20
--SELECT *
--FROM Transactiondb
--WHERE CardID = 20
--ORDER BY TransactionID DESC

--SELECT *
--FROM FraudFlag
--WHERE TransactionID = 555

--SELECT Threshold, Active
--FROM RiskRule

--SELECT *
--FROM FraudFlag
--WHERE FlagID = 23


CREATE TABLE Card
(
    CardID INT IDENTITY(1,1) PRIMARY KEY,
    CustomerID INT,
    CardNumberMasked NVARCHAR(20),
    Status VARCHAR(20) DEFAULT 'Active',

    FOREIGN KEY (CustomerID)
    REFERENCES Customer(CustomerID)
)

INSERT INTO Card
(CustomerID, CardNumberMasked, Status)
VALUES
(1, 'XXXX-1234', 'Active'),
(1, 'XXXX-5678', 'Blocked'),
(2, 'XXXX-9012','Active' )

SELECT * FROM Card

DELETE FROM Card
WHERE CardID IN (11, 12, 13)

CREATE TABLE Merchant
(
    MerchantID INT IDENTITY(1,1) PRIMARY KEY,
    MerchantName NVARCHAR(100),
    Category NVARCHAR(50)
)


INSERT INTO Merchant (MerchantName, Category)
VALUES
('Amazon', 'E-commerce'),
('Flipkart', 'E-commerce'),
('Reliance Fresh', 'Grocery'),
('Croma', 'Electronics'),
('Myntra', 'Clothing'),
('DMart', 'Grocery'),
('Apple Store', 'Electronics'),
('Zomato', 'Food'),
('Swiggy', 'Food'),
('MakeMyTrip', 'Travel')

SELECT * FROM Merchant


CREATE TABLE TransactionDB
(
    TransactionID BIGINT IDENTITY(1,1) PRIMARY KEY,
    CardID INT,
    MerchantID INT,
    Amount DECIMAL(12,2) NOT NULL,
    OccurredAt DATETIME2(6) NOT NULL,
    Status VARCHAR(20) DEFAULT 'Pending',

    FOREIGN KEY (CardID)
    REFERENCES Card(CardID),

    FOREIGN KEY (MerchantID)
    REFERENCES Merchant(MerchantID)
)



SELECT COUNT(*) AS TotalRecords
FROM FraudShield_Transactions

SELECT TOP 10 *
FROM FraudShield_Transactions

INSERT INTO TransactionDB
    (CardID, MerchantID, Amount, OccurredAt, Status)
SELECT
    CardID,
    MerchantID,
    Amount,
    OccurredAt,
    Status
FROM FraudShield_Transactions

SELECT COUNT(*) AS TotalTransactions
FROM TransactionDB

SELECT TOP 10 *
FROM TransactionDB
ORDER BY TransactionID DESC



CREATE TABLE FraudFlag
(
    FlagID INT IDENTITY(1,1) PRIMARY KEY,
    TransactionID BIGINT,
    RiskScore DECIMAL(5,2),
    Reason VARCHAR(200),
    FlaggedAt DATETIME2(6),
    ReviewStatus NVARCHAR(20) DEFAULT 'Pending',

    FOREIGN KEY (TransactionID)
    REFERENCES Transactiondb(TransactionID)
)
INSERT INTO FraudFlag
(TransactionID, RiskScore, Reason, FlaggedAt, ReviewStatus)
VALUES
(2, 75.50, 'Multiple transactions in a short time', SYSDATETIME(), 'Pending'),
(3, 90.00, 'Unusual transaction amount', SYSDATETIME(), 'Pending'),
(4, 85.50, 'Suspicious merchant activity', SYSDATETIME(), 'Approved'),
(7, 95.00, 'High value transaction', SYSDATETIME(), 'Pending'),
(10, 80.00, 'Unusual spending pattern', SYSDATETIME(), 'Rejected')


CREATE TABLE RiskRule
(
    RuleID INT IDENTITY(1,1) PRIMARY KEY,
    RuleName NVARCHAR(100),
    Threshold DECIMAL(10,2),
    Active BIT DEFAULT 1
)


INSERT INTO RiskRule (RuleName, Threshold, Active)
VALUES
('High Transaction Amount', 50000, 1),
('Multiple Transactions', 5, 1),
('Unusual Spending Pattern', 10000, 1),
('Dormant Card Activity', 1, 1),
('International Transaction', 20000, 1),
('Rapid Transactions', 3, 1),
('High Risk Merchant', 80, 1),
('Daily Transaction Limit', 100000, 1),
('Repeated Failed Transactions', 3, 1),
('Suspicious Location Change', 5000, 0)

SELECT * FROM RiskRule

SELECT TOP 15 TransactionID
FROM TransactionDB
ORDER BY TransactionID

INSERT INTO FraudFlag
(TransactionID, RiskScore, Reason, FlaggedAt, ReviewStatus)
VALUES
(355, 65.00, 'Unusual transaction frequency', SYSDATETIME(), 'Pending'),
(356, 72.50, 'Multiple transactions detected', SYSDATETIME(), 'Pending'),
(357, 88.00, 'Suspicious transaction pattern', SYSDATETIME(), 'Pending'),
(358, 91.50, 'High risk transaction activity', SYSDATETIME(), 'Pending'),
(359, 78.00, 'Unusual spending behavior', SYSDATETIME(), 'Pending'),
(360, 85.00, 'Rapid successive transactions', SYSDATETIME(), 'Pending'),
(361, 69.00, 'Unusual transaction amount', SYSDATETIME(), 'Pending'),
(362, 95.00, 'Potential fraudulent activity', SYSDATETIME(), 'Pending'),
(363, 81.00, 'Suspicious merchant activity', SYSDATETIME(), 'Pending'),
(364, 74.00, 'Abnormal spending pattern', SYSDATETIME(), 'Pending')



INSERT INTO Merchant (MerchantName, Category)
VALUES
('BookMyShow', 'Entertainment'),
('BigBasket', 'Grocery'),
('Ajio', 'Fashion'),
('IRCTC', 'Travel'),
('Uber', 'Transport'),
('Paytm', 'Finance'),
('PVR Cinemas', 'Entertainment'),
('Ola', 'Transport'),
('Tata Neu', 'Shopping'),
('Nykaa', 'Beauty')
SELECT * FROM Merchant


-- creting index for transcation table 

CREATE NONCLUSTERED INDEX IX_TransactionDB_CardID_OccurredAt
ON TransactionDB (CardID, OccurredAt)
EXEC sp_helpindex 'TransactionDB'


-- check conditions

INSERT INTO Customer (CustomerID, FirstName, LastName, Email)
VALUES (1, 'Test', 'User', 'test@gmail.com')

INSERT INTO Card (CustomerID, CardNumberMasked, Status)
VALUES (100, 'XXXX-9999', 'Active')

INSERT INTO Customer (FirstName, LastName, Email)
VALUES ('Test', 'User', 'arun@gmail.com')

INSERT INTO TransactionDB
(CardID, MerchantID, Amount, OccurredAt, Status)
VALUES
(1, 1, NULL, SYSDATETIME(), 'Approved')

INSERT INTO TransactionDB
(CardID, MerchantID, Amount, OccurredAt, Status)
VALUES
(1, 1, -500, SYSDATETIME(), 'Approved')

SELECT
    fk.name AS ForeignKeyName,
    OBJECT_NAME(fk.parent_object_id) AS ChildTable,
    COL_NAME(fkc.parent_object_id, fkc.parent_column_id) AS ChildColumn,
    OBJECT_NAME(fk.referenced_object_id) AS ParentTable,
    COL_NAME(fkc.referenced_object_id, fkc.referenced_column_id) AS ParentColumn
FROM sys.foreign_keys fk
JOIN sys.foreign_key_columns fkc
    ON fk.object_id = fkc.constraint_object_id


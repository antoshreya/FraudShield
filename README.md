# Meridian Pay FraudShield
### Real-Time Card-Not-Present Fraud Detection System

## 1. Project Overview

Meridian Pay FraudShield is a real-time Card-Not-Present (CNP) fraud detection system developed using C# and .NET 10 with SQL Server.

The application evaluates card transactions using configurable fraud detection rules, calculates risk scores, and makes automated transaction decisions. It identifies suspicious transaction patterns using transaction amount thresholds and velocity checking.

The system classifies transactions into three categories:

- **Approved:** Low-risk transactions.
- **Flagged:** Medium-risk transactions that require manual review.
- **Declined:** High-risk transactions that trigger automatic card blocking.

FraudShield also provides a live monitoring dashboard, merchant risk analytics, scheduled fraud flag escalation, dormant card detection, and transaction processing metrics.

The application follows a layered architecture to separate database operations, business logic, transaction processing, and user interaction.

---

## 2. Project Objectives

The main objectives of FraudShield are:

- Detect suspicious card-not-present transactions using predefined fraud rules.
- Calculate risk scores for individual transactions.
- Automatically approve, flag, or decline transactions based on risk levels.
- Prevent further suspicious activity by blocking high-risk cards.
- Generate cardholder notifications and fraud analyst alerts.
- Support manual review of pending fraud flags.
- Process multiple transactions using asynchronous queue-based processing.
- Monitor merchant-level transaction and fraud statistics.
- Identify dormant cards and escalate overdue fraud flags.
- Monitor application performance through a real-time dashboard.

---

## 3. Key Features

### 3.1 Transaction Processing

- Retrieve transaction records from SQL Server.
- Accept manually entered transactions.
- Submit transactions to a processing queue.
- Process transactions using background workers.
- Track submitted, processed, and failed transactions.
- Support asynchronous transaction processing.

### 3.2 Fraud Detection and Risk Scoring

FraudShield evaluates transactions using configurable fraud detection rules.

**Transaction Amount Rule**

- Retrieves active risk thresholds from the database.
- Checks transaction amounts against configured thresholds.
- Adds risk points when an active threshold is exceeded.
- Ignores inactive risk rules.

**Velocity Checking**

- Uses a rolling five-minute transaction window.
- Monitors the number of transactions associated with a card.
- Triggers the velocity rule when more than five transactions occur within the window.
- Adds risk points when the velocity limit is exceeded.

### 3.3 Risk-Based Transaction Decisions

The application calculates a risk score based on the fraud rules.

| Risk Score | Decision | Description |
|---|---|---|
| Below 40 | Approved | Transaction is approved. |
| 40–79 | Flagged | Transaction requires manual review. |
| 80–100 | Declined | Transaction is declined and the associated card is blocked. |

The final risk score is capped at 100.

### 3.4 Automatic Card Blocking

- Automatically blocks cards associated with high-risk transactions.
- Declines transactions with risk scores of 80 or above.
- Stores corresponding fraud flags in SQL Server.
- Prevents duplicate automatic block events for the same card and transaction.

### 3.5 Fraud Alert Management

- Generates cardholder notification messages when a card is automatically blocked.
- Adds fraud analyst alerts to an in-memory queue.
- Tracks cardholder notification counts.
- Tracks analyst alert counts.
- Tracks failed alert operations.

**Note:** The current implementation records notification messages in memory. It does not integrate with external SMS, email, or push notification providers.

### 3.6 Manual Fraud Review

- Displays pending fraud flags.
- Allows analysts to select a fraud flag using its ID.
- Supports approval and rejection of pending flags.
- Updates fraud flag and associated transaction statuses in the database.

### 3.7 Real-Time Dashboard

The application provides a console-based dashboard with automatic refresh functionality.

It displays:

- Merchant risk snapshots.
- Total transactions per merchant.
- Total transaction amount.
- Fraud flag count.
- Average risk score.
- Five most recent pending fraud flags.
- Total submitted transactions.
- Total processed transactions.
- Transactions scored per second.
- Failed transaction count.
- Last decision latency.
- Maximum decision latency.
- Escalated fraud flag count.
- Automatic card blocking and notification statistics.

The dashboard refresh waiting interval is three seconds, excluding the time required to retrieve and display data.

### 3.8 Background Processing and Analytics

- Scheduled monitoring of pending fraud flags.
- Escalation of overdue fraud flags to a senior analyst queue.
- Detection of cards with no transactions during the last 90 days.
- Identification of cards without transaction history.
- Merchant-level risk aggregation.
- Concurrent transaction and background processing.

### 3.9 Performance Optimization

- Database indexing for frequently accessed columns.
- Asynchronous database operations.
- Queue-based transaction processing.
- Thread-safe collections for concurrent operations.
- Merchant risk aggregation queries.
- Transaction processing latency monitoring.

---

## 4. Technology Stack

| Technology | Purpose |
|---|---|
| C# | Application development |
| .NET 10 | Application framework |
| SQL Server | Relational database |
| ADO.NET | Database connectivity and operations |
| Microsoft.Data.SqlClient | SQL Server communication |
| NUnit | Unit testing |
| Moq | Mocking dependencies during testing |
| Visual Studio 2026 | Development environment |
| Git | Version control |
| GitHub | Source code repository |
| Jira | Sprint and task management |

---

## 5. System Architecture

FraudShield follows a layered architecture to separate responsibilities and improve maintainability.

### Application Flow

```text
              Operator
                  |
                  v
             Main Menu
                  |
                  v
              Dashboard
                  |
                  v
             Service Layer
                  |
          +-------+-------+
          |               |
          v               v
       DAO Layer      Background
          |           Processing
          v               |
      SQL Server          v
                     Transaction Queue
                          |
                          v
                    Fraud Evaluation
                          |
              +-----------+-----------+
              |           |           |
              v           v           v
           Approved    Flagged     Declined
                                      |
                                      v
                                Card Blocking
                                      |
                                      v
                                  Alerts
```

### Layer Responsibilities

**Main Layer**

- Provides the console-based menu.
- Accepts operator input.
- Calls the appropriate service methods.
- Displays application results.

**Service Layer**

- Contains business logic.
- Evaluates transactions.
- Calculates risk scores.
- Determines transaction decisions.
- Coordinates DAO operations and background services.

**DAO Layer**

- Handles SQL Server database operations.
- Retrieves transaction information.
- Inserts and updates records.
- Retrieves merchant risk statistics.
- Executes database queries.

**Entities Layer**

- Contains application data models.
- Represents transactions, cards, merchants, fraud flags, and merchant risk snapshots.

**Background Layer**

- Handles scheduled background operations.
- Manages alert generation.
- Monitors pending fraud flags.

**Streaming Layer**

- Manages queue-based transaction processing.
- Supports background transaction workers.

**Analytics Layer**

- Handles merchant-level analytics and risk statistics.

**Util Layer**

- Contains database connectivity and supporting utilities.

**Exceptions Layer**

- Contains custom application exception handling.

---

## 6. Project Folder Structure

The following represents the main application structure based on the implemented modules.

```text
FraudShield/
│
├── Analytics/
│   └── FraudAnalytics.cs
│
├── Background/
│   ├── AlertService.cs
│   └── ScheduledSweep.cs
│
├── Dao/
│   ├── FraudShieldDao.cs
│   └── IFraudShieldDao.cs
│
├── Entities/
│   ├── Card.cs
│   ├── Transaction.cs
│   ├── FraudFlag.cs
│   ├── Merchant.cs
│   └── MerchantRiskSnapshot.cs
│
├── Exceptions/
│
├── Main/
│   ├── MainModule.cs
│   └── Dashboard.cs
│
├── Service/
│   ├── FraudShieldService.cs
│   └── IFraudShieldService.cs
│
├── Streaming/
│   ├── TransactionQueue.cs
│   └── TransactionProducer.cs
│
├── Util/
│   └── DBConnection.cs
│
├── appsettings.json
│
└── FraudShield.csproj

FraudShield.Tests/
│
├── UnitTests/
│
└── FraudShield.Tests.csproj
```

*Note: The structure illustrates the main modules and files discussed in the project. Additional files, test classes, and configuration files may be present in the actual solution.*

---

## 7. Database Design

**Database Name:** `FraudShieldDB`

SQL Server is used for persistent storage of application data.

The database stores information related to customers, cards, merchants, transactions, fraud flags, and risk rules.

### Main Database Tables

| Table | Purpose |
|---|---|
| Customer | Stores customer information. |
| Card | Stores card details and card status. |
| Merchant | Stores merchant information. |
| Transactiondb | Stores transaction records. |
| FraudFlag | Stores suspicious transaction flags and risk scores. |
| RiskRule | Stores configurable fraud detection rules and thresholds. |

The database uses primary keys, foreign keys, constraints, and indexes to maintain data integrity and improve query performance.

### Database Indexing

Indexes are used to improve frequently executed database queries.

The project includes indexes for:

- Card ID and transaction timestamp.
- Fraud flag transaction ID.
- Merchant ID in transaction records.

The additional indexes include:

- `IX_FraudFlag_TransactionID`
- `IX_Transactiondb_MerchantID`

These indexes help improve fraud flag lookup and merchant aggregation operations.

---

## 8. Application Dashboard Options

The application provides the following seven menu options.

| Option | Feature | Description |
|---|---|---|
| 1 | Live Dashboard (Auto-Refresh) | Displays merchant risk snapshots, pending flags, transaction metrics, and alert statistics. |
| 2 | Review Pending Flag by ID | Allows the operator to review and update pending fraud flags. |
| 3 | Process Pending DB Transactions | Retrieves and processes pending transactions from the database. |
| 4 | Run Concurrent 200-Merchant Aggregation | Executes merchant risk aggregation and displays execution time. |
| 5 | Detect Dormant Cards (90 Days) | Identifies cards without recent transaction activity. |
| 6 | Enter Manual Transaction | Allows the operator to create and evaluate a transaction manually. |
| 7 | Exit Safely | Stops application processing and performs shutdown operations. |

---

## 9. Prerequisites

Before running the application, ensure the following software is installed:

1. Windows operating system.
2. Visual Studio 2026.
3. .NET 10 SDK.
4. SQL Server.
5. SQL Server Management Studio (SSMS).
6. Git.

Verify the .NET SDK installation:

```powershell
dotnet --version
```

Verify Git installation:

```powershell
git --version
```

---

## 10. Database Setup Instructions

### Step 1: Open SQL Server Management Studio

Open SSMS and connect to your SQL Server instance.

### Step 2: Create the Database

Execute the database creation script:

```sql
CREATE DATABASE FraudShieldDB
```

### Step 3: Select the Database

```sql
USE FraudShieldDB
```

### Step 4: Create Database Tables

Execute the project SQL scripts in the appropriate order to create:

- Customer
- Card
- Merchant
- Transactiondb
- FraudFlag
- RiskRule

Ensure that primary keys, foreign keys, and required constraints are created.

### Step 5: Insert Initial Data

Execute the provided data insertion scripts to populate the database with the required sample customers, cards, merchants, transactions, and risk rules.

### Step 6: Create Database Indexes

Execute the database indexing scripts to create the required indexes.

### Step 7: Verify Database Creation

Run:

```sql
USE FraudShieldDB

SELECT name
FROM sys.tables
ORDER BY name
```

This displays the tables created in the database.

*Important: Use the actual SQL scripts included in the repository. Execute the table creation and sample-data scripts before running the application.*

---

## 11. Application Configuration

The application uses `appsettings.json` to store database configuration.

Update the connection string according to your SQL Server instance.

Example:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=YOUR_SERVER_NAME;Database=FraudShieldDB;Trusted_Connection=True;TrustServerCertificate=True;"
  }
}
```

Replace `YOUR_SERVER_NAME` with your SQL Server instance name.

If the application uses a different connection string key, retain the key expected by the existing database utility.

**Security Guidelines:**

- Do not commit database passwords to GitHub.
- Do not upload confidential connection details.
- Keep environment-specific configuration outside the public repository.
- Use appropriate authentication and permissions for database access.

---

## 12. Clone the Repository

Open PowerShell or the Visual Studio terminal.

Clone the repository:

```powershell
git clone YOUR_GITHUB_REPOSITORY_URL
```

Navigate into the project directory:

```powershell
cd FraudShield
```

Open the solution in Visual Studio.

If the solution file is present, open the `.sln` file.

---

## 13. Build and Run the Application

### Step 1: Restore NuGet Packages

```powershell
dotnet restore
```

This restores all required project dependencies.

### Step 2: Build the Application

```powershell
dotnet build
```

This compiles the application and checks for build errors.

### Step 3: Run the Application

From the solution directory, execute:

```powershell
dotnet run --project path\to\FraudShield.csproj
```

Replace the path with the actual location of the main application project file.

### Step 4: Select a Dashboard Option

After launching the application, select one of the seven available menu options.

---

## 14. Running Unit Tests

FraudShield uses NUnit for unit testing and Moq for mocking DAO dependencies.

### Step 1: Restore Test Dependencies

```powershell
dotnet restore
```

### Step 2: Execute Unit Tests

```powershell
dotnet test
```

This executes the tests available in the solution.

### Step 3: Build the Test Project

```powershell
dotnet build
```

Ensure the solution builds successfully after test implementation.

### Testing Coverage

The test suite should cover:

- Positive test cases.
- Negative test cases.
- Boundary test cases.
- Risk score calculation.
- Transaction approval.
- Transaction flagging.
- Automatic card blocking.
- Velocity checking.
- Amount threshold evaluation.
- DAO interaction using Moq.
- Exception handling.
- Alert generation.

---

## 15. Performance Requirements

The application is designed to evaluate high transaction volumes and monitor processing performance.

| Requirement | Target |
|---|---|
| Transaction throughput | 500 transactions per second |
| Performance test duration | 30 seconds |
| Decision latency | Below 2 seconds |
| Merchant aggregation | Support 200 merchants |
| Dashboard refresh waiting interval | 3 seconds |
| Velocity window | 5 minutes |
| Maximum transactions in velocity window | 5 |

Performance results must be measured during testing. These values represent the intended requirements and should not be interpreted as achieved results without corresponding test evidence.

---

## 16. Exception Handling

The application includes exception handling to manage unexpected situations during execution.

Examples include:

- Database connection failures.
- Invalid transaction input.
- Missing transaction records.
- Invalid fraud flag IDs.
- Database query failures.
- Transaction processing failures.
- Alert processing failures.

The application should display meaningful error messages and continue operating where possible.

---

## 17. Version Control

Git is used for source code management, and GitHub is used to maintain the remote repository.

Common Git commands:

### Initialize Repository

```powershell
git init
```

### Check File Changes

```powershell
git status
```

### Add Files

```powershell
git add .
```

### Commit Changes

```powershell
git commit -m "Initial FraudShield implementation"
```

### Add Remote Repository

```powershell
git remote add origin YOUR_GITHUB_REPOSITORY_URL
```

### Push Changes

```powershell
git push -u origin main
```

### Create a New Branch

```powershell
git checkout -b feature-branch
```

### Merge a Branch

```powershell
git checkout main
git merge feature-branch
```

---

## 18. Agile Project Management

The project is organized into four development sprints using Jira.

| Sprint | Sprint Name | Main Deliverables |
|---|---|---|
| Sprint 1 | Database and Transaction Processing | Database design, database connectivity, transaction queue, manual transaction entry. |
| Sprint 2 | Fraud Detection and Alert Management | Risk scoring, velocity checks, automatic blocking, alerts, manual fraud review. |
| Sprint 3 | Dashboard and Performance Optimization | Live dashboard, merchant analytics, scheduled escalation, dormant card detection, performance optimization. |
| Sprint 4 | Testing and Documentation | NUnit testing, Moq testing, integration testing, performance testing, README, final integration. |

The Jira project contains eight Epics covering the major functional and technical areas of the application.

---

## 19. Future Enhancements

The following improvements can be considered for future versions:

- Integrate an external SMS or email notification provider.
- Introduce a web-based monitoring dashboard.
- Add configurable fraud detection rules through the user interface.
- Implement role-based access for operators and fraud analysts.
- Add advanced fraud detection techniques.
- Introduce detailed audit logs for transaction decisions.
- Add historical fraud trend analysis.
- Improve monitoring and reporting capabilities.

---

## 20. Project Limitations

- The current application is a console-based system.
- Cardholder and analyst notifications are stored in in-memory queues and are not delivered through external notification services.
- Fraud detection is based on configured transaction amount and velocity rules.
- The application depends on SQL Server for persistent data storage.
- Performance must be evaluated in the target execution environment.
- The application is a project implementation and is not connected to a live banking payment network.

---

## 21. Conclusion

Meridian Pay FraudShield demonstrates the implementation of a real-time card-not-present fraud detection system using C#, .NET 10, and SQL Server.

The application combines rule-based fraud detection, risk scoring, automatic card blocking, manual fraud review, queue-based transaction processing, background monitoring, and merchant-level analytics.

The layered architecture separates business logic from database operations, while NUnit and Moq support independent testing of application functionality.

The project demonstrates practical implementation of database management, asynchronous programming, concurrent processing, fraud detection, performance monitoring, and software testing.

---

## 22. Acknowledgement

The project implementation and documentation were developed with development assistance. The code and documentation were reviewed and tested as part of the development process.
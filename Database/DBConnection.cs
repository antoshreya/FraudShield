
using Microsoft.Data.SqlClient;
using System.Data;

namespace FraudShield.Util
{
    public enum DbParamKind
    {
        Int,
        BigInt,
        Decimal,
        NVarChar,
        VarChar,
        DateTime2
    }

    public sealed class DbParam
    {
        public string Name { get; }
        public object? Value { get; }
        public DbParamKind Kind { get; }
        public int Size { get; }
        public byte Precision { get; }
        public byte Scale { get; }

        private DbParam(
            string name,
            object? value,
            DbParamKind kind,
            int size = 0,
            byte precision = 0,
            byte scale = 0)
        {
            Name = name;
            Value = value;
            Kind = kind;
            Size = size;
            Precision = precision;
            Scale = scale;
        }

        public static DbParam Int(string name, int value) =>
            new DbParam(name, value, DbParamKind.Int);

        public static DbParam BigInt(string name, long value) =>
            new DbParam(name, value, DbParamKind.BigInt);

        public static DbParam Decimal(
            string name, decimal value, byte precision, byte scale) =>
            new DbParam(
                name, value, DbParamKind.Decimal,
                precision: precision, scale: scale);

        public static DbParam NVarChar(string name, string value, int size) =>
            new DbParam(name, value, DbParamKind.NVarChar, size: size);

        public static DbParam VarChar(string name, string value, int size) =>
            new DbParam(name, value, DbParamKind.VarChar, size: size);

        public static DbParam DateTime2(string name, DateTime value) =>
            new DbParam(name, value, DbParamKind.DateTime2);

        internal void AddTo(SqlCommand command)
        {
            object dbValue = Value ?? DBNull.Value;

            SqlParameter param = Kind switch
            {
                DbParamKind.Int =>
                    command.Parameters.Add(Name, SqlDbType.Int),

                DbParamKind.BigInt =>
                    command.Parameters.Add(Name, SqlDbType.BigInt),

                DbParamKind.Decimal => CreateDecimalParameter(command),

                DbParamKind.NVarChar =>
                    command.Parameters.Add(Name, SqlDbType.NVarChar, Size),

                DbParamKind.VarChar =>
                    command.Parameters.Add(Name, SqlDbType.VarChar, Size),

                DbParamKind.DateTime2 =>
                    command.Parameters.Add(Name, SqlDbType.DateTime2),

                _ => throw new ArgumentOutOfRangeException(nameof(Kind))
            };

            param.Value = dbValue;
        }

        private SqlParameter CreateDecimalParameter(SqlCommand command)
        {
            SqlParameter param =
                command.Parameters.Add(Name, SqlDbType.Decimal);

            param.Precision = Precision;
            param.Scale = Scale;

            return param;
        }
    }

    public sealed class DbRow
    {
        private readonly SqlDataReader _reader;

        internal DbRow(SqlDataReader reader)
        {
            _reader = reader;
        }

        public object? this[string columnName] => _reader[columnName];

        public int GetInt32(string columnName) =>
            Convert.ToInt32(_reader[columnName]);

        public int GetInt32(int ordinal) =>
            Convert.ToInt32(_reader.GetValue(ordinal));

        public decimal GetDecimal(string columnName) =>
            Convert.ToDecimal(_reader[columnName]);

        public DateTime GetDateTime(string columnName) =>
            Convert.ToDateTime(_reader[columnName]);

        public string GetString(string columnName) =>
            Convert.ToString(_reader[columnName]) ?? string.Empty;
    }

    public sealed class DbTransactionSession
    {
        private readonly SqlConnection _connection;
        private readonly SqlTransaction _transaction;

        internal DbTransactionSession(
            SqlConnection connection,
            SqlTransaction transaction)
        {
            _connection = connection;
            _transaction = transaction;
        }

        public int ExecuteNonQuery(
            string query,
            params DbParam[] parameters)
        {
            using SqlCommand command =
                new SqlCommand(query, _connection, _transaction);

            foreach (DbParam param in parameters)
                param.AddTo(command);

            return command.ExecuteNonQuery();
        }

        public List<T> ExecuteReader<T>(
            string query,
            Func<DbRow, T> mapper,
            IReadOnlyList<DbParam>? parameters = null)
        {
            using SqlCommand command =
                new SqlCommand(query, _connection, _transaction);

            if (parameters != null)
            {
                foreach (DbParam param in parameters)
                    param.AddTo(command);
            }

            List<T> results = new List<T>();

            using SqlDataReader reader = command.ExecuteReader();

            DbRow row = new DbRow(reader);

            while (reader.Read())
                results.Add(mapper(row));

            return results;
        }
    }

    public class DBConnection
    {
        private static SqlConnection GetConnection()
        {
            string connectionString = PropertyUtil.GetPropertyString();

            SqlConnection connection =
                new SqlConnection(connectionString);

            connection.Open();

            return connection;
        }

        private static async Task<SqlConnection> GetConnectionAsync(
            CancellationToken cancellationToken = default)
        {
            string connectionString = PropertyUtil.GetPropertyString();

            SqlConnection connection =
                new SqlConnection(connectionString);

            await connection.OpenAsync(cancellationToken);

            return connection;
        }

        public virtual void TestConnection(
            string errorMessage = "Database connection failed.")
        {
            try
            {
                using SqlConnection connection = GetConnection();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"{errorMessage} Details: {ex.Message}", ex);
            }
        }

        public virtual int ExecuteNonQuery(
            string query,
            string errorMessage,
            params DbParam[] parameters)
        {
            try
            {
                using SqlConnection connection = GetConnection();

                using SqlCommand command =
                    CreateCommand(query, connection, parameters);

                return command.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"{errorMessage} Details: {ex.Message}", ex);
            }
        }

        public virtual object? ExecuteScalar(
            string query,
            string errorMessage,
            params DbParam[] parameters)
        {
            try
            {
                using SqlConnection connection = GetConnection();

                using SqlCommand command =
                    CreateCommand(query, connection, parameters);

                return command.ExecuteScalar();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"{errorMessage} Details: {ex.Message}", ex);
            }
        }

        public virtual List<T> ExecuteReader<T>(
            string query,
            Func<DbRow, T> mapper,
            string errorMessage,
            params DbParam[] parameters)
        {
            try
            {
                using SqlConnection connection = GetConnection();

                using SqlCommand command =
                    CreateCommand(query, connection, parameters);

                using SqlDataReader reader = command.ExecuteReader();

                List<T> results = new List<T>();

                DbRow row = new DbRow(reader);

                while (reader.Read())
                    results.Add(mapper(row));

                return results;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"{errorMessage} Details: {ex.Message}", ex);
            }
        }

        public virtual T? ExecuteReaderSingle<T>(
            string query,
            Func<DbRow, T> mapper,
            string errorMessage,
            params DbParam[] parameters)
        {
            try
            {
                using SqlConnection connection = GetConnection();

                using SqlCommand command =
                    CreateCommand(query, connection, parameters);

                using SqlDataReader reader = command.ExecuteReader();

                if (!reader.Read())
                    return default;

                return mapper(new DbRow(reader));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"{errorMessage} Details: {ex.Message}", ex);
            }
        }

        public virtual async Task<List<T>> ExecuteReaderAsync<T>(
            string query,
            Func<DbRow, T> mapper,
            string errorMessage,
            CancellationToken cancellationToken = default,
            params DbParam[] parameters)
        {
            try
            {
                await using SqlConnection connection =
                    await GetConnectionAsync(cancellationToken);

                await using SqlCommand command =
                    CreateCommand(query, connection, parameters);

                await using SqlDataReader reader =
                    await command.ExecuteReaderAsync(cancellationToken);

                List<T> results = new List<T>();

                DbRow row = new DbRow(reader);

                while (await reader.ReadAsync(cancellationToken))
                    results.Add(mapper(row));

                return results;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"{errorMessage} Details: {ex.Message}", ex);
            }
        }

        public virtual async Task<T?> ExecuteReaderSingleAsync<T>(
            string query,
            Func<DbRow, T> mapper,
            string errorMessage,
            CancellationToken cancellationToken = default,
            params DbParam[] parameters)
        {
            try
            {
                await using SqlConnection connection =
                    await GetConnectionAsync(cancellationToken);

                await using SqlCommand command =
                    CreateCommand(query, connection, parameters);

                await using SqlDataReader reader =
                    await command.ExecuteReaderAsync(cancellationToken);

                if (!await reader.ReadAsync(cancellationToken))
                    return default;

                return mapper(new DbRow(reader));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"{errorMessage} Details: {ex.Message}", ex);
            }
        }

        public virtual bool ExecuteInTransaction(
            Func<DbTransactionSession, bool> work,
            string errorMessage)
        {
            try
            {
                using SqlConnection connection = GetConnection();

                using SqlTransaction dbTx =
                    connection.BeginTransaction();

                try
                {
                    DbTransactionSession session =
                        new DbTransactionSession(connection, dbTx);

                    bool shouldCommit = work(session);

                    if (shouldCommit)
                        dbTx.Commit();
                    else
                        dbTx.Rollback();

                    return shouldCommit;
                }
                catch
                {
                    dbTx.Rollback();
                    throw;
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"{errorMessage} Details: {ex.Message}", ex);
            }
        }

        private static SqlCommand CreateCommand(
            string query,
            SqlConnection connection,
            params DbParam[] parameters)
        {
            SqlCommand command = new SqlCommand(query, connection);

            foreach (DbParam param in parameters)
                param.AddTo(command);

            return command;
        }
    }
}

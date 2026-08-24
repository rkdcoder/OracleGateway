using Microsoft.SqlServer.Server;
using OracleGateway.SqlClr.Http;
using OracleGateway.SqlClr.Protocol;
using System.Collections;
using System.Data.SqlTypes;

namespace OracleGateway.SqlClr
{
    public static class OracleGatewayFunctions
    {
        [SqlFunction(DataAccess = DataAccessKind.None, SystemDataAccess = SystemDataAccessKind.None,
            IsDeterministic = false, IsPrecise = false, FillRowMethodName = nameof(FillQueryRow),
            TableDefinition = "oracleRow NVARCHAR(MAX)")]
        public static IEnumerable OracleQuery(
            [SqlFacet(MaxSize = 2048)] SqlString baseUrl,
            [SqlFacet(MaxSize = 4000)] SqlString apiKey,
            [SqlFacet(MaxSize = 128)] SqlString apiKeyHeader,
            [SqlFacet(MaxSize = -1)] SqlString payload,
            SqlInt32 timeoutMilliseconds,
            SqlBoolean skipCertificateValidation)
        {
            return Invoke(GatewayOperation.Query, baseUrl, apiKey, apiKeyHeader, payload,
                timeoutMilliseconds, skipCertificateValidation);
        }

        [SqlFunction(DataAccess = DataAccessKind.None, SystemDataAccess = SystemDataAccessKind.None,
            IsDeterministic = false, IsPrecise = false, FillRowMethodName = nameof(FillExecuteRow),
            TableDefinition = "rowsAffected INT, outputParameters NVARCHAR(MAX)")]
        public static IEnumerable OracleExecute(
            [SqlFacet(MaxSize = 2048)] SqlString baseUrl,
            [SqlFacet(MaxSize = 4000)] SqlString apiKey,
            [SqlFacet(MaxSize = 128)] SqlString apiKeyHeader,
            [SqlFacet(MaxSize = -1)] SqlString payload,
            SqlInt32 timeoutMilliseconds,
            SqlBoolean skipCertificateValidation)
        {
            return Invoke(GatewayOperation.Execute, baseUrl, apiKey, apiKeyHeader, payload,
                timeoutMilliseconds, skipCertificateValidation);
        }

        [SqlFunction(DataAccess = DataAccessKind.None, SystemDataAccess = SystemDataAccessKind.None,
            IsDeterministic = false, IsPrecise = false, FillRowMethodName = nameof(FillScalarRow),
            TableDefinition = "value NVARCHAR(MAX), outputParameters NVARCHAR(MAX)")]
        public static IEnumerable OracleScalar(
            [SqlFacet(MaxSize = 2048)] SqlString baseUrl,
            [SqlFacet(MaxSize = 4000)] SqlString apiKey,
            [SqlFacet(MaxSize = 128)] SqlString apiKeyHeader,
            [SqlFacet(MaxSize = -1)] SqlString payload,
            SqlInt32 timeoutMilliseconds,
            SqlBoolean skipCertificateValidation)
        {
            return Invoke(GatewayOperation.Scalar, baseUrl, apiKey, apiKeyHeader, payload,
                timeoutMilliseconds, skipCertificateValidation);
        }

        [SqlFunction(DataAccess = DataAccessKind.None, SystemDataAccess = SystemDataAccessKind.None,
            IsDeterministic = false, IsPrecise = false, FillRowMethodName = nameof(FillProcedureRow),
            TableDefinition = "outputParameters NVARCHAR(MAX), resultSet NVARCHAR(MAX)")]
        public static IEnumerable OracleProcedure(
            [SqlFacet(MaxSize = 2048)] SqlString baseUrl,
            [SqlFacet(MaxSize = 4000)] SqlString apiKey,
            [SqlFacet(MaxSize = 128)] SqlString apiKeyHeader,
            [SqlFacet(MaxSize = -1)] SqlString payload,
            SqlInt32 timeoutMilliseconds,
            SqlBoolean skipCertificateValidation)
        {
            return Invoke(GatewayOperation.Procedure, baseUrl, apiKey, apiKeyHeader, payload,
                timeoutMilliseconds, skipCertificateValidation);
        }

        public static void FillQueryRow(object source, out SqlString oracleRow)
        {
            oracleRow = SqlStringValue(((GatewayResultRow)source).OracleRow);
        }

        public static void FillExecuteRow(object source, out SqlInt32 rowsAffected, out SqlString outputParameters)
        {
            var row = (GatewayResultRow)source;
            rowsAffected = row.RowsAffected.HasValue ? new SqlInt32(row.RowsAffected.Value) : SqlInt32.Null;
            outputParameters = SqlStringValue(row.OutputParameters);
        }

        public static void FillScalarRow(object source, out SqlString value, out SqlString outputParameters)
        {
            var row = (GatewayResultRow)source;
            value = SqlStringValue(row.Value);
            outputParameters = SqlStringValue(row.OutputParameters);
        }

        public static void FillProcedureRow(object source, out SqlString outputParameters, out SqlString resultSet)
        {
            var row = (GatewayResultRow)source;
            outputParameters = SqlStringValue(row.OutputParameters);
            resultSet = SqlStringValue(row.ResultSet);
        }

        private static SqlString SqlStringValue(string value) => value == null ? SqlString.Null : new SqlString(value);

        private static IEnumerable Invoke(GatewayOperation operation, SqlString baseUrl, SqlString apiKey,
            SqlString apiKeyHeader, SqlString payload, SqlInt32 timeoutMilliseconds,
            SqlBoolean skipCertificateValidation)
        {
            string header = apiKeyHeader.IsNull || string.IsNullOrWhiteSpace(apiKeyHeader.Value)
                ? "X-Api-Key" : apiKeyHeader.Value.Trim();
            return GatewayHttpClient.Invoke(operation,
                baseUrl.IsNull ? null : baseUrl.Value,
                apiKey.IsNull ? null : apiKey.Value,
                header,
                payload.IsNull ? null : payload.Value,
                timeoutMilliseconds.IsNull ? (int?)null : timeoutMilliseconds.Value,
                !skipCertificateValidation.IsNull && skipCertificateValidation.Value);
        }
    }
}

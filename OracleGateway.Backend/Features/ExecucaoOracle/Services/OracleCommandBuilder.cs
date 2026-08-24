using System.Data;
using Oracle.ManagedDataAccess.Client;
using OracleGateway.Backend.Features.ExecucaoOracle.Dtos;
using OracleGateway.Backend.Features.ExecucaoOracle.Interfaces;

namespace OracleGateway.Backend.Features.ExecucaoOracle.Services;

public sealed class OracleCommandBuilder(
    IOracleParameterFactory parameterFactory)
{
    public OracleCommand Text(
        OracleConnection connection,
        string sql,
        IReadOnlyList<OracleParameterDto>? parameters,
        int timeoutSeconds,
        OracleTransaction? transaction = null)
    {
        return CreateCommand(
            connection: connection,
            commandType: CommandType.Text,
            commandText: sql,
            parameters: parameters,
            timeoutSeconds: timeoutSeconds,
            transaction: transaction,
            allowRefCursor: false);
    }

    public OracleCommand Procedure(
        OracleConnection connection,
        string procedure,
        IReadOnlyList<OracleParameterDto>? parameters,
        int timeoutSeconds,
        OracleTransaction? transaction = null)
    {
        return CreateCommand(
            connection: connection,
            commandType: CommandType.StoredProcedure,
            commandText: procedure,
            parameters: parameters,
            timeoutSeconds: timeoutSeconds,
            transaction: transaction,
            allowRefCursor: true);
    }

    private OracleCommand CreateCommand(
        OracleConnection connection,
        CommandType commandType,
        string commandText,
        IReadOnlyList<OracleParameterDto>? parameters,
        int timeoutSeconds,
        OracleTransaction? transaction,
        bool allowRefCursor)
    {
        var command = connection.CreateCommand();

        try
        {
            command.BindByName = true;
            command.CommandType = commandType;
            command.CommandText = commandText;
            command.CommandTimeout = timeoutSeconds;

            if (transaction is not null)
            {
                command.Transaction = transaction;
            }

            if (parameters is not null)
            {
                foreach (var parameter in parameters)
                {
                    var oracleParameter = parameterFactory.Create(
                        parameter,
                        allowRefCursor);

                    command.Parameters.Add(oracleParameter);
                }
            }

            return command;
        }
        catch
        {
            command.Dispose();
            throw;
        }
    }
}

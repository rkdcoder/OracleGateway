## **Installation Instructions**

### 1. Compile the Code

Open a terminal in the root of your project folder and run:

```sh
dotnet clean
dotnet restore
dotnet build -c Release -v detailed > build.log
```

### 2. Generate the Hash for SQL Server Assembly Signing

Run the following PowerShell commands:

```powershell
# Path to the DLL
$dllPath = "C:\SOURCES\OracleGateway\OracleGateway.SqlClr\artifacts\OracleGateway.SqlClr.dll"

# Calculate SHA512 hash
$hash = Get-FileHash -Path $dllPath -Algorithm SHA512

# Convert the hash to a binary string in the format 0xA1B2C3...
$binaryHex = "0x" + ($hash.Hash -split "(..)" | Where-Object { $_ } | ForEach-Object { $_ }) -join ""

# Output the hash
Write-Host ($binaryHex -replace " ", "")
```

Copy the generated hash for use in the next step.

---

### 3. Register the Assembly in SQL Server

In SQL Server Management Studio (SSMS), connect to the `master` database and execute:

```sql
EXEC sp_add_trusted_assembly 
    @hash = {paste_the_generated_hash_here},
    @description = N'OracleGateway for run Oracle commands';
```

Register the assembly (update the path if needed):

```sql
CREATE ASSEMBLY OracleGateway
FROM 'C:\Lib\OracleGateway.SqlClr.dll'
WITH PERMISSION_SET = UNSAFE;
```

---

### 4. Create the Table-Valued Functions

```sql
USE [master]
GO

SET ANSI_NULLS OFF
GO

SET QUOTED_IDENTIFIER OFF
GO

CREATE FUNCTION [dbo].[OracleExecuteClr](@BaseUrl [nvarchar](2048), @ApiKey [nvarchar](4000), @ApiKeyHeader [nvarchar](256), @Payload [nvarchar](max), @TimeoutMilliseconds [int], @SkipCertificateValidation [bit])
RETURNS  TABLE (
	[rowsAffected] [int] NULL,
	[outputParameters] [nvarchar](max) NULL
) WITH EXECUTE AS CALLER
AS 
EXTERNAL NAME [OracleGateway].[OracleGateway.SqlClr.OracleGatewayFunctions].[OracleExecute]
GO


USE [master]
GO

SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO


CREATE FUNCTION [dbo].[OracleExecute]
(
    @Payload NVARCHAR(MAX),
    @TimeoutMilliseconds INT = NULL,
    @SkipCertificateValidation BIT = NULL
)
RETURNS TABLE
AS
RETURN
(
    /*
    FINALIDADE:
      Executa INSERT, UPDATE, DELETE ou MERGE no Oracle.

    EXEMPLO MÍNIMO:

      DECLARE @Payload NVARCHAR(MAX) = N'
      {
        "sql":"INSERT INTO OPCU_CARTEIRA_USER (NR_MATRICULA, NM_USUARIO, NM_USUARIO_INCLUSAO, DT_INCLUSAO, NM_USUARIO_ALTERACAO, DT_ALTERACAO) VALUES (:matricula, :usuario, :usuarioInclusao, SYSDATE, :usuarioAlteracao, SYSDATE)",
        "database":"CABT_DESEN6",
        "parameters":[
          {
            "name":"matricula",
            "type":"Int64",
            "direction":"Input",
            "value":2200,
            "size":null,
            "precision":null,
            "scale":null
          },
          {
            "name":"usuario",
            "type":"String",
            "direction":"Input",
            "value":"RODRIGO.KMIECIK",
            "size":100,
            "precision":null,
            "scale":null
          },
          {
            "name":"usuarioInclusao",
            "type":"String",
            "direction":"Input",
            "value":"JOAO.SILVA",
            "size":100,
            "precision":null,
            "scale":null
          },
          {
            "name":"usuarioAlteracao",
            "type":"String",
            "direction":"Input",
            "value":"JOAO.SILVA",
            "size":100,
            "precision":null,
            "scale":null
          }
        ],
        "timeoutSeconds":60,
        "correlationId":null,
        "caller":null
      }';

      SELECT
          rowsAffected,
          outputParameters
      FROM master.dbo.OracleExecute
      (
          @Payload,
          75000,
          0
      );

    RETORNO:
      rowsAffected informa quantas linhas foram afetadas.
      outputParameters contém parâmetros de saída em JSON, se existirem.

    TRANSAÇÃO:
      Não colocar COMMIT ou ROLLBACK no SQL do payload.
      O Backend executa COMMIT no sucesso e ROLLBACK no erro.

    ERROS:
      Erros Oracle, HTTP, TLS e timeout são lançados como erro SQL CLR.
    */

    SELECT
        E.rowsAffected,
        E.outputParameters
    FROM dbo.OracleExecuteClr
    (
        'https://oraclegateway.mydomain.com/',
        N'sk_prd_4d5SDKw5dBID57dw687F86TEWG6hg6e34G345Eg21asdws',
        N'X-Api-Key',
        @Payload,
        ISNULL(@TimeoutMilliseconds, 75000),
        ISNULL(@SkipCertificateValidation, 0)
    ) AS E
);
GO

USE [master]
GO

SET ANSI_NULLS OFF
GO

SET QUOTED_IDENTIFIER OFF
GO

CREATE FUNCTION [dbo].[OracleProcedureClr](@BaseUrl [nvarchar](2048), @ApiKey [nvarchar](4000), @ApiKeyHeader [nvarchar](256), @Payload [nvarchar](max), @TimeoutMilliseconds [int], @SkipCertificateValidation [bit])
RETURNS  TABLE (
	[outputParameters] [nvarchar](max) NULL,
	[resultSet] [nvarchar](max) NULL
) WITH EXECUTE AS CALLER
AS 
EXTERNAL NAME [OracleGateway].[OracleGateway.SqlClr.OracleGatewayFunctions].[OracleProcedure]
GO

USE [master]
GO

SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO


CREATE FUNCTION [dbo].[OracleProcedure]
(
    @Payload NVARCHAR(MAX),
    @TimeoutMilliseconds INT = NULL,
    @SkipCertificateValidation BIT = NULL
)
RETURNS TABLE
AS
RETURN
(
    /*
    FINALIDADE:
      Executa uma stored procedure ou package procedure Oracle.

    EXEMPLO MÍNIMO:

DECLARE @Payload NVARCHAR(MAX) = N'
{
          "procedure":"PCK_TESTE.ADD_DATA",
          "database":"CABT_DESEN6",
          "parameters":[
            {
              "name":"p_param1",
              "type":"String",
              "direction":"Input",
              "value":"ABC_DEF",
              "size":null,
              "precision":null,
              "scale":null
            },
            {
              "name":"p_param2",
              "type":"String",
              "direction":"Input",
              "value":"A1B2C3",
              "size":null,
              "precision":null,
              "scale":null
            },
            {
              "name":"p_param3",
              "type":"String",
              "direction":"Input",
              "value":"SIST_ORIGEM",
              "size":null,
              "precision":null,
              "scale":null
            },
            {
              "name":"p_param4",
              "type":"String",
              "direction":"Input",
              "value":"SIST_DESTINO",
              "size":null,
              "precision":null,
              "scale":null
            },
            {
              "name":"p_param5",
              "type":"Clob",
              "direction":"Input",
              "value":"{\"a\":\"b\"}",
              "size":null,
              "precision":null,
              "scale":null
            },
            {
              "name":"p_param6",
              "type":"Int64",
              "direction":"Output",
              "value":null,
              "size":null,
              "precision":null,
              "scale":null
            }
          ],
          "timeoutSeconds":60,
          "correlationId":null,
          "caller":null
        }';

SELECT
    outputParameters,
    resultSet
FROM master.dbo.OracleProcedure
(
    @Payload,
    75000,
    0
);


    RETORNO:
      outputParameters contém os parâmetros OUT em JSON.
      resultSet contém o REF CURSOR em JSON, quando existir.

    RESTRIÇÃO:
      O Backend aceita no máximo um parâmetro REF CURSOR.

    TRANSAÇÃO:
      Não colocar COMMIT ou ROLLBACK no payload.
      O Backend executa COMMIT no sucesso e ROLLBACK no erro.

    ERROS:
      Erros Oracle, HTTP, TLS e timeout são lançados como erro SQL CLR.
    */

    SELECT
        P.outputParameters,
        P.resultSet
    FROM dbo.OracleProcedureClr
    (
        'https://oraclegateway.mydomain.com/',
        N'sk_prd_4d5SDKw5dBID57dw687F86TEWG6hg6e34G345Eg21asdws',
        N'X-Api-Key',
        @Payload,
        ISNULL(@TimeoutMilliseconds, 75000),
        ISNULL(@SkipCertificateValidation, 0)
    ) AS P
);
GO

USE [master]
GO

SET ANSI_NULLS OFF
GO

SET QUOTED_IDENTIFIER OFF
GO

CREATE FUNCTION [dbo].[OracleQueryClr](@BaseUrl [nvarchar](2048), @ApiKey [nvarchar](4000), @ApiKeyHeader [nvarchar](256), @Payload [nvarchar](max), @TimeoutMilliseconds [int], @SkipCertificateValidation [bit])
RETURNS  TABLE (
	[oracleRow] [nvarchar](max) NULL
) WITH EXECUTE AS CALLER
AS 
EXTERNAL NAME [OracleGateway].[OracleGateway.SqlClr.OracleGatewayFunctions].[OracleQuery]
GO

USE [master]
GO

SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO


CREATE   FUNCTION [dbo].[OracleQuery]
(
    @Payload NVARCHAR(MAX),
    @TimeoutMilliseconds INT = NULL,
    @SkipCertificateValidation BIT = NULL
)
RETURNS TABLE
AS
RETURN
(
    /*
    FINALIDADE:
      Executa uma consulta SELECT no Oracle.

        EXEMPLO MÍNIMO:

        DECLARE @Payload NVARCHAR(MAX) = N'
        {
          "sql":"SELECT CD_PESSOA, NR_MATRICULA FROM USER WHERE NR_MATRICULA = :matricula",
          "database":"CABT_DESEN6",
          "parameters":[
            {
              "name":"matricula",
              "type":"Int64",
              "direction":"Input",
              "value":2200,
              "size":null,
              "precision":null,
              "scale":null
            }
          ],
          "timeoutSeconds":60,
          "correlationId":null,
          "caller":null
        }';

        SELECT
            TRY_CONVERT(
                NUMERIC(38,0),
                JSON_VALUE(G.oracleRow, '$[0]')
            ) AS CD_PESSOA,

            TRY_CONVERT(
                NUMERIC(38,0),
                JSON_VALUE(G.oracleRow, '$[1]')
            ) AS NR_MATRICULA
        FROM master.dbo.OracleQuery
        (
            @Payload,
            75000,
            0
        ) AS G;

    oracleRow é um array JSON posicional.
    A ordem dos índices é a mesma ordem do SELECT Oracle:

    SELECT CD_PESSOA, NR_MATRICULA
           $[0]       $[1]

    RETORNO:
      oracleRow contém um array JSON.
      As posições seguem a ordem das colunas do SELECT Oracle:
        $[0] = primeira coluna;
        $[1] = segunda coluna;
        etc.

    ERROS:
      Erros Oracle, HTTP, TLS e timeout são lançados como erro SQL CLR.
    */

    SELECT
        Q.oracleRow
    FROM dbo.OracleQueryClr
    (
        'https://oraclegateway.mydomain.com/',
        N'sk_prd_4d5SDKw5dBID57dw687F86TEWG6hg6e34G345Eg21asdws',
        N'X-Api-Key',
        @Payload,
        ISNULL(@TimeoutMilliseconds, 75000),
        ISNULL(@SkipCertificateValidation, 0)
    ) AS Q
);
GO

USE [master]
GO

SET ANSI_NULLS OFF
GO

SET QUOTED_IDENTIFIER OFF
GO

CREATE FUNCTION [dbo].[OracleScalarClr](@BaseUrl [nvarchar](2048), @ApiKey [nvarchar](4000), @ApiKeyHeader [nvarchar](256), @Payload [nvarchar](max), @TimeoutMilliseconds [int], @SkipCertificateValidation [bit])
RETURNS  TABLE (
	[value] [nvarchar](max) NULL,
	[outputParameters] [nvarchar](max) NULL
) WITH EXECUTE AS CALLER
AS 
EXTERNAL NAME [OracleGateway].[OracleGateway.SqlClr.OracleGatewayFunctions].[OracleScalar]
GO

USE [master]
GO

SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO


CREATE FUNCTION [dbo].[OracleScalar]
(
    @Payload NVARCHAR(MAX),
    @TimeoutMilliseconds INT = NULL,
    @SkipCertificateValidation BIT = NULL
)
RETURNS TABLE
AS
RETURN
(
    /*
    FINALIDADE:
      Executa uma consulta Oracle que retorna um único valor.

    EXEMPLO MÍNIMO:

      DECLARE @Payload NVARCHAR(MAX) = N'
      {
        "sql":"SELECT COUNT(*) FROM USER WHERE DT_ADMISSAO > :dataAdmissao",
        "database":"CABT_DESEN6",
        "parameters":[
          {
            "name":"dataAdmissao",
            "type":"Date",
            "direction":"Input",
            "value":"2020-10-10T00:00:00",
            "size":null,
            "precision":null,
            "scale":null
          }
        ],
        "timeoutSeconds":60,
        "correlationId":null,
        "caller":null
      }';

      SELECT
          TRY_CONVERT(BIGINT, value) AS quantidade
      FROM master.dbo.OracleScalar
      (
          @Payload,
          75000,
          0
      );

    RETORNO:
      value contém o valor escalar em JSON.
      outputParameters contém parâmetros de saída, se existirem.

    EXEMPLOS DE VALUE:
      Número: 123
      Texto:  "ABC"
      Nulo:   null

    ERROS:
      Erros Oracle, HTTP, TLS e timeout são lançados como erro SQL CLR.
    */

    SELECT
        S.value,
        S.outputParameters
    FROM dbo.OracleScalarClr
    (
        'https://oraclegateway.mydomain.com/',
        N'sk_prd_4d5SDKw5dBID57dw687F86TEWG6hg6e34G345Eg21asdws',
        N'X-Api-Key',
        @Payload,
        ISNULL(@TimeoutMilliseconds, 75000),
        ISNULL(@SkipCertificateValidation, 0)
    ) AS S
);
GO


```
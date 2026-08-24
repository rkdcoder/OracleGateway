using OracleGateway.SqlClr.Protocol;
using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Text;

namespace OracleGateway.SqlClr.Http
{
    internal enum GatewayOperation { Query, Execute, Scalar, Procedure }

    internal static class GatewayHttpClient
    {
        private const int DefaultTimeoutMilliseconds = 75_000;
        private const int MaximumTimeoutMilliseconds = 600_000;
        private const int MaxPayloadBytes = 4 * 1024 * 1024;

        internal static IEnumerable Invoke(GatewayOperation operation, string baseUrl, string apiKey,
            string apiKeyHeader, string payload, int? timeoutMilliseconds, bool skipCertificateValidation)
        {
            Uri baseUri;
            if (string.IsNullOrWhiteSpace(baseUrl) ||
                !Uri.TryCreate(AppendSlash(baseUrl.Trim()), UriKind.Absolute, out baseUri) ||
                (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp))
                throw new ArgumentException("BaseUrl deve ser uma URL HTTP ou HTTPS absoluta.", nameof(baseUrl));
            if (!string.IsNullOrEmpty(baseUri.UserInfo) || !string.IsNullOrEmpty(baseUri.Query) || !string.IsNullOrEmpty(baseUri.Fragment))
                throw new ArgumentException("BaseUrl não pode conter credenciais, query string ou fragmento.", nameof(baseUrl));
            if (string.IsNullOrWhiteSpace(apiKey)) throw new ArgumentException("ApiKey é obrigatória.", nameof(apiKey));
            if (string.IsNullOrWhiteSpace(apiKeyHeader) || !IsValidHeaderName(apiKeyHeader))
                throw new ArgumentException("ApiKeyHeader deve ser um nome de cabeçalho HTTP válido.", nameof(apiKeyHeader));
            if (string.IsNullOrWhiteSpace(payload)) throw new ArgumentException("Payload JSON é obrigatório.", nameof(payload));

            int timeout = timeoutMilliseconds ?? DefaultTimeoutMilliseconds;
            if (timeout <= 0 || timeout > MaximumTimeoutMilliseconds)
                throw new ArgumentOutOfRangeException(nameof(timeoutMilliseconds),
                    "TimeoutMilliseconds deve estar entre 1 e " + MaximumTimeoutMilliseconds + ".");

            byte[] payloadBytes = new UTF8Encoding(false, true).GetBytes(payload);
            if (payloadBytes.Length > MaxPayloadBytes)
                throw new ArgumentException("Payload excede o limite local de " + MaxPayloadBytes + " bytes.", nameof(payload));

            return new GatewayResponseEnumerable(operation, new Uri(baseUri, RelativePath(operation)),
                apiKey, apiKeyHeader, payloadBytes, timeout, skipCertificateValidation);
        }

        private static string AppendSlash(string value) => value.EndsWith("/", StringComparison.Ordinal) ? value : value + "/";

        private static string RelativePath(GatewayOperation operation)
        {
            switch (operation)
            {
                case GatewayOperation.Query: return "internal/oracle/v1/query";
                case GatewayOperation.Execute: return "internal/oracle/v1/execute";
                case GatewayOperation.Scalar: return "internal/oracle/v1/scalar";
                case GatewayOperation.Procedure: return "internal/oracle/v1/procedure";
                default: throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        private static bool IsValidHeaderName(string value)
        {
            foreach (char c in value)
            {
                bool valid = char.IsLetterOrDigit(c) || c == '!' || c == '#' || c == '$' || c == '%' ||
                             c == '&' || c == '\'' || c == '*' || c == '+' || c == '-' || c == '.' ||
                             c == '^' || c == '_' || c == '`' || c == '|' || c == '~';
                if (!valid) return false;
            }
            return true;
        }
    }

    internal sealed class GatewayResponseEnumerable : IEnumerable
    {
        private readonly GatewayOperation _operation;
        private readonly Uri _endpoint;
        private readonly string _apiKey;
        private readonly string _apiKeyHeader;
        private readonly byte[] _payload;
        private readonly int _timeout;
        private readonly bool _skipCertificateValidation;

        internal GatewayResponseEnumerable(GatewayOperation operation, Uri endpoint, string apiKey,
            string apiKeyHeader, byte[] payload, int timeout, bool skipCertificateValidation)
        {
            _operation = operation; _endpoint = endpoint; _apiKey = apiKey; _apiKeyHeader = apiKeyHeader;
            _payload = payload; _timeout = timeout; _skipCertificateValidation = skipCertificateValidation;
        }

        public IEnumerator GetEnumerator() => new GatewayResponseEnumerator(_operation, _endpoint,
            _apiKey, _apiKeyHeader, _payload, _timeout, _skipCertificateValidation);
    }

    internal sealed class GatewayResponseEnumerator : IEnumerator, IDisposable
    {
        private const int MaxQueryLineBytes = 4 * 1024 * 1024;
        private const long MaxQueryResponseBytes = 110L * 1024 * 1024;
        private const int MaxJsonResponseBytes = 20 * 1024 * 1024;
        private const int MaxErrorResponseBytes = 512 * 1024;

        private readonly GatewayOperation _operation;
        private readonly Uri _endpoint;
        private readonly string _apiKey;
        private readonly string _apiKeyHeader;
        private readonly byte[] _payload;
        private readonly int _timeout;
        private readonly bool _skipCertificateValidation;
        private HttpWebRequest _request;
        private HttpWebResponse _response;
        private BoundedUtf8LineReader _reader;
        private bool _initialized;
        private bool _done;
        private bool _completeReceived;
        private int _statusCode;
        private string _correlationId;
        private GatewayResultRow _current;

        internal GatewayResponseEnumerator(GatewayOperation operation, Uri endpoint, string apiKey,
            string apiKeyHeader, byte[] payload, int timeout, bool skipCertificateValidation)
        {
            _operation = operation; _endpoint = endpoint; _apiKey = apiKey; _apiKeyHeader = apiKeyHeader;
            _payload = payload; _timeout = timeout; _skipCertificateValidation = skipCertificateValidation;
        }

        public object Current => _current;

        public bool MoveNext()
        {
            if (_done) return false;
            try
            {
                if (!_initialized) Initialize();

                if (_statusCode < 200 || _statusCode > 299)
                    throw JsonUtility.GatewayException(_statusCode, _reader.ReadToEnd(), _correlationId);

                if (_operation != GatewayOperation.Query)
                {
                    string body = _reader.ReadToEnd();
                    if (JsonUtility.TryGetBoolean(body, "success") != true)
                        throw JsonUtility.GatewayException(_statusCode, body, _correlationId);
                    _current = BuildConventionalResult(body);
                    _done = true;
                    Cleanup();
                    return true;
                }

                while (true)
                {
                    string line = _reader.ReadLine();
                    if (line == null)
                    {
                        if (!_completeReceived)
                            throw new InvalidOperationException("OracleGateway INCOMPLETE_STREAM: a resposta terminou sem o evento complete." + CorrelationSuffix());
                        _done = true; Cleanup(); return false;
                    }
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    string kind = JsonUtility.TryGetString(line, "kind");
                    if (string.Equals(kind, "schema", StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(kind, "row", StringComparison.OrdinalIgnoreCase))
                    {
                        string values = JsonUtility.TryGetRawProperty(line, "values");
                        if (values == null) throw new FormatException("Evento row sem a propriedade values.");
                        _current = new GatewayResultRow { OracleRow = values };
                        return true;
                    }
                    if (string.Equals(kind, "complete", StringComparison.OrdinalIgnoreCase))
                    {
                        _completeReceived = true;
                        _done = true; Cleanup(); return false;
                    }
                    if (string.Equals(kind, "error", StringComparison.OrdinalIgnoreCase))
                        throw JsonUtility.GatewayException(_statusCode, line, _correlationId);
                    throw new FormatException("Evento NDJSON desconhecido recebido do OracleGateway: " + (kind ?? "<sem kind>"));
                }
            }
            catch (Exception ex)
            {
                Cleanup();
                _done = true;
                if (ex is WebException)
                {
                    var web = (WebException)ex;
                    string code = web.Status == WebExceptionStatus.Timeout ? "HTTP_TIMEOUT" : "HTTP_CLIENT_FAILURE";
                    throw new InvalidOperationException("OracleGateway " + code + ": " + web.Message + CorrelationSuffix(), web);
                }
                if (ex is InvalidOperationException && ex.Message.StartsWith("OracleGateway ", StringComparison.Ordinal)) throw;
                throw new InvalidOperationException("OracleGateway CLIENT_FAILURE: " + ex.Message + CorrelationSuffix(), ex);
            }
        }

        private GatewayResultRow BuildConventionalResult(string body)
        {
            string outputs = JsonUtility.TryGetRawProperty(body, "outputParameters") ?? "[]";
            switch (_operation)
            {
                case GatewayOperation.Execute:
                    string metadata = JsonUtility.TryGetRawProperty(body, "metadata");
                    return new GatewayResultRow
                    {
                        RowsAffected = metadata == null ? null : JsonUtility.TryGetInt32(metadata, "rowsAffected"),
                        OutputParameters = outputs
                    };
                case GatewayOperation.Scalar:
                    return new GatewayResultRow
                    {
                        Value = JsonUtility.TryGetRawProperty(body, "value") ?? "null",
                        OutputParameters = outputs
                    };
                case GatewayOperation.Procedure:
                    return new GatewayResultRow
                    {
                        OutputParameters = outputs,
                        ResultSet = JsonUtility.TryGetRawProperty(body, "resultSet") ?? "null"
                    };
                default: throw new ArgumentOutOfRangeException();
            }
        }

        private void Initialize()
        {
            _initialized = true;
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            _request = (HttpWebRequest)WebRequest.Create(_endpoint);
            _request.Method = "POST";
            _request.ContentType = "application/json; charset=utf-8";
            _request.Accept = _operation == GatewayOperation.Query ? "application/x-ndjson" : "application/json";
            _request.UserAgent = "OracleGateway.SqlClr/1.1";
            _request.Timeout = _timeout;
            _request.ReadWriteTimeout = _timeout;
            _request.KeepAlive = true;
            _request.Pipelined = false;
            _request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            _request.Headers.Add(_apiKeyHeader, _apiKey);
            _request.ContentLength = _payload.Length;
            _request.ServicePoint.Expect100Continue = false;
            if (_skipCertificateValidation)
                _request.ServerCertificateValidationCallback = (sender, certificate, chain, errors) => true;

            using (Stream stream = _request.GetRequestStream()) stream.Write(_payload, 0, _payload.Length);
            try { _response = (HttpWebResponse)_request.GetResponse(); }
            catch (WebException ex)
            {
                _response = ex.Response as HttpWebResponse;
                if (_response == null) throw;
            }

            _statusCode = (int)_response.StatusCode;
            _correlationId = _response.Headers["X-Correlation-Id"];
            Stream response = _response.GetResponseStream() ?? Stream.Null;
            if (_statusCode < 200 || _statusCode > 299)
                _reader = new BoundedUtf8LineReader(response, MaxErrorResponseBytes, MaxErrorResponseBytes);
            else if (_operation == GatewayOperation.Query)
                _reader = new BoundedUtf8LineReader(response, MaxQueryLineBytes, MaxQueryResponseBytes);
            else
                _reader = new BoundedUtf8LineReader(response, MaxJsonResponseBytes, MaxJsonResponseBytes);
        }

        private string CorrelationSuffix() => string.IsNullOrWhiteSpace(_correlationId)
            ? string.Empty : " [CorrelationId: " + _correlationId + "]";

        public void Reset() => throw new NotSupportedException();
        public void Dispose() { _done = true; Cleanup(); }
        private void Cleanup()
        {
            try { _reader?.Dispose(); } catch { }
            _reader = null;
            try { _response?.Dispose(); } catch { }
            _response = null;
            try { _request?.Abort(); } catch { }
            _request = null;
        }
    }
}

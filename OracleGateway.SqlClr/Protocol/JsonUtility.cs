using System;
using System.Globalization;
using System.Text;

namespace OracleGateway.SqlClr.Protocol
{
    internal static class JsonUtility
    {
        internal static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var result = new StringBuilder(value.Length + 16);
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\"': result.Append("\\\""); break;
                    case '\\': result.Append("\\\\"); break;
                    case '\b': result.Append("\\b"); break;
                    case '\f': result.Append("\\f"); break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    case '\t': result.Append("\\t"); break;
                    default:
                        if (c < 32) result.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else result.Append(c);
                        break;
                }
            }
            return result.ToString();
        }

        internal static string TryGetString(string json, string propertyName)
        {
            string raw = TryGetRawProperty(json, propertyName);
            if (string.IsNullOrEmpty(raw) || raw[0] != '\"') return null;
            return DecodeJsonString(raw);
        }

        internal static bool? TryGetBoolean(string json, string propertyName)
        {
            string raw = TryGetRawProperty(json, propertyName);
            if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase)) return false;
            return null;
        }

        internal static int? TryGetInt32(string json, string propertyName)
        {
            string raw = TryGetRawProperty(json, propertyName);
            int value;
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : (int?)null;
        }

        // Extrai o valor bruto de uma propriedade do objeto JSON atual, preservando
        // arrays, objetos, strings, números, booleanos e null sem desserialização.
        internal static string TryGetRawProperty(string json, string propertyName)
        {
            if (string.IsNullOrWhiteSpace(json) || string.IsNullOrEmpty(propertyName)) return null;
            int i = SkipWhitespace(json, 0);
            if (i >= json.Length || json[i] != '{') return null;
            i++;

            while (i < json.Length)
            {
                i = SkipWhitespace(json, i);
                if (i < json.Length && json[i] == '}') return null;
                if (i >= json.Length || json[i] != '\"') return null;

                int keyEnd = ScanString(json, i);
                string key = DecodeJsonString(json.Substring(i, keyEnd - i));
                i = SkipWhitespace(json, keyEnd);
                if (i >= json.Length || json[i] != ':') return null;
                i = SkipWhitespace(json, i + 1);
                int valueEnd = ScanValue(json, i);

                if (string.Equals(key, propertyName, StringComparison.OrdinalIgnoreCase))
                    return json.Substring(i, valueEnd - i);

                i = SkipWhitespace(json, valueEnd);
                if (i < json.Length && json[i] == ',') { i++; continue; }
                if (i < json.Length && json[i] == '}') return null;
                return null;
            }
            return null;
        }

        internal static Exception GatewayException(int statusCode, string body, string correlationId)
        {
            string error = TryGetRawProperty(body, "error");
            string source = error ?? body;
            string code = TryGetString(source, "code") ?? (statusCode > 0 ? "HTTP_" + statusCode : "GATEWAY_ERROR");
            string message = TryGetString(source, "message") ?? "O OracleGateway rejeitou ou não concluiu a operação.";
            string oracleCode = TryGetString(source, "oracleCode");

            var text = new StringBuilder("OracleGateway ").Append(code);
            if (!string.IsNullOrWhiteSpace(oracleCode)) text.Append(" (").Append(oracleCode).Append(')');
            text.Append(": ").Append(message);
            if (!string.IsNullOrWhiteSpace(correlationId)) text.Append(" [CorrelationId: ").Append(correlationId).Append(']');
            return new InvalidOperationException(text.ToString());
        }

        private static int ScanValue(string json, int start)
        {
            if (start >= json.Length) throw new FormatException("JSON incompleto.");
            char first = json[start];
            if (first == '\"') return ScanString(json, start);
            if (first == '{' || first == '[')
            {
                char open = first;
                char close = first == '{' ? '}' : ']';
                int depth = 0;
                bool inString = false;
                bool escaped = false;
                for (int i = start; i < json.Length; i++)
                {
                    char c = json[i];
                    if (inString)
                    {
                        if (escaped) escaped = false;
                        else if (c == '\\') escaped = true;
                        else if (c == '\"') inString = false;
                        continue;
                    }
                    if (c == '\"') { inString = true; continue; }
                    if (c == open) depth++;
                    else if (c == close && --depth == 0) return i + 1;
                }
                throw new FormatException("JSON composto incompleto.");
            }

            int end = start;
            while (end < json.Length && json[end] != ',' && json[end] != '}' && json[end] != ']') end++;
            while (end > start && char.IsWhiteSpace(json[end - 1])) end--;
            if (end == start) throw new FormatException("Valor JSON vazio.");
            return end;
        }

        private static int ScanString(string json, int start)
        {
            bool escaped = false;
            for (int i = start + 1; i < json.Length; i++)
            {
                char c = json[i];
                if (escaped) { escaped = false; continue; }
                if (c == '\\') { escaped = true; continue; }
                if (c == '\"') return i + 1;
            }
            throw new FormatException("String JSON incompleta.");
        }

        private static string DecodeJsonString(string raw)
        {
            if (raw.Length < 2 || raw[0] != '\"' || raw[raw.Length - 1] != '\"')
                throw new FormatException("String JSON inválida.");
            var value = new StringBuilder(raw.Length - 2);
            for (int i = 1; i < raw.Length - 1; i++)
            {
                char c = raw[i];
                if (c != '\\') { value.Append(c); continue; }
                if (++i >= raw.Length - 1) throw new FormatException("Escape JSON inválido.");
                c = raw[i];
                switch (c)
                {
                    case '\"': value.Append('\"'); break;
                    case '\\': value.Append('\\'); break;
                    case '/': value.Append('/'); break;
                    case 'b': value.Append('\b'); break;
                    case 'f': value.Append('\f'); break;
                    case 'n': value.Append('\n'); break;
                    case 'r': value.Append('\r'); break;
                    case 't': value.Append('\t'); break;
                    case 'u':
                        if (i + 4 >= raw.Length) throw new FormatException("Escape Unicode inválido.");
                        value.Append((char)int.Parse(raw.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException("Escape JSON desconhecido.");
                }
            }
            return value.ToString();
        }

        private static int SkipWhitespace(string value, int index)
        {
            while (index < value.Length && char.IsWhiteSpace(value[index])) index++;
            return index;
        }
    }
}

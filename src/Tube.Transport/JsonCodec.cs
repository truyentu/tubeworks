using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using Tube.Contracts;

namespace Tube.Transport
{
    public static class JsonCodec
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        public static string Serialize<T>(T value)
        {
            if (value == null) throw new ProtocolException("InvalidJson", "Null payload is not supported.");
            try
            {
                using (var buffer = new MemoryStream())
                {
                    Serializer<T>().WriteObject(buffer, value);
                    return Utf8.GetString(buffer.ToArray());
                }
            }
            catch (SerializationException error) { throw new ProtocolException("InvalidJson", "Payload cannot be serialized.", error); }
        }
        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ProtocolException("InvalidJson", "JSON payload is empty.");
            CheckSingleObject(json); // DataContractJsonReader can otherwise ignore a trailing root value.
            try
            {
                var bytes = Utf8.GetBytes(json);
                if (bytes.Length > FrameCodec.MaxFrameBytes) throw new ProtocolException("OversizeFrame", "JSON payload exceeds frame limit.");
                var quotas = new XmlDictionaryReaderQuotas { MaxDepth = 64, MaxArrayLength = 100000, MaxStringContentLength = FrameCodec.MaxFrameBytes };
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(bytes, 0, bytes.Length, Utf8, quotas, null))
                {
                    var value = (T)Serializer<T>().ReadObject(reader);
                    while (reader.Read())
                        if (reader.NodeType != XmlNodeType.Whitespace) throw new ProtocolException("InvalidJson", "Trailing JSON data is not supported.");
                    if (value == null) throw new ProtocolException("InvalidJson", "Null JSON value is not supported.");
                    return value;
                }
            }
            catch (ProtocolException) { throw; }
            catch (Exception error) when (error is SerializationException || error is XmlException || error is ArgumentException || error is InvalidCastException)
            { throw new ProtocolException("InvalidJson", "Malformed or incompatible JSON payload.", error); }
        }
        private static DataContractJsonSerializer Serializer<T>() => new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 100000, UseSimpleDictionaryFormat = true });
        private static void CheckSingleObject(string json)
        {
            var stack = new char[64]; int depth = 0; bool quoted = false, escaped = false, started = false, ended = false;
            foreach (char c in json)
            {
                if (quoted)
                {
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') quoted = false;
                    continue;
                }
                bool whitespace = c == ' ' || c == '\t' || c == '\r' || c == '\n';
                if (!started) { if (whitespace) continue; if (c != '{') throw new ProtocolException("InvalidJson", "Expected one JSON object."); started = true; }
                else if (ended) { if (!whitespace) throw new ProtocolException("InvalidJson", "Trailing JSON content."); continue; }
                if (c == '"') quoted = true;
                else if (c == '{' || c == '[')
                {
                    if (depth == stack.Length) throw new ProtocolException("InvalidJson", "JSON depth limit exceeded.");
                    stack[depth++] = c;
                }
                else if (c == '}' || c == ']')
                {
                    if (depth == 0 || stack[--depth] != (c == '}' ? '{' : '[')) throw new ProtocolException("InvalidJson", "Unbalanced JSON object/array.");
                    if (depth == 0) ended = true;
                }
            }
            if (!ended || quoted) throw new ProtocolException("InvalidJson", "Truncated JSON object.");
        }
    }
}

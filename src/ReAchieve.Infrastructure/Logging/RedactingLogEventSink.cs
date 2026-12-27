using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using ReAchieve.Core.Security;

namespace ReAchieve.Infrastructure.Logging;

/// <summary>
/// Safety net in front of every real sink: whatever any library or future code logs, the <c>key</c> and
/// <c>steamid</c> query parameters are redacted (via <see cref="SecretRedactor"/>, the one rule) in the message
/// template, in all properties (nested ones included) and in the exception text. Events that need no change pass
/// through untouched. The primary defence is not logging URLs with secrets in the first place
/// (<see cref="Steam.SteamRequestLoggingHandler"/>); this layer exists so a mistake elsewhere cannot leak.
/// </summary>
public sealed class RedactingLogEventSink(ILogEventSink inner) : ILogEventSink, IDisposable
{
    private static readonly MessageTemplateParser Parser = new();

    public void Dispose() => (inner as IDisposable)?.Dispose();

    public void Emit(LogEvent logEvent)
    {
        var template = logEvent.MessageTemplate;
        var redactedText = SecretRedactor.Redact(template.Text);
        if (!ReferenceEquals(redactedText, template.Text) && redactedText != template.Text)
        {
            template = Parser.Parse(redactedText!);
        }

        var properties = logEvent.Properties.Select(p => new LogEventProperty(p.Key, RedactValue(p.Value))).ToList();

        inner.Emit(new LogEvent(logEvent.Timestamp, logEvent.Level, RedactException(logEvent.Exception), template, properties, logEvent.TraceId ?? default, logEvent.SpanId ?? default));
    }

    private static LogEventPropertyValue RedactValue(LogEventPropertyValue value) => value switch
    {
        ScalarValue { Value: null } => value,
        ScalarValue { Value: string s } => SecretRedactor.Redact(s) is { } r && r != s ? new ScalarValue(r) : value,
        ScalarValue { Value: { } o } when o is not (bool or char or byte or sbyte or short or ushort or int or uint or long or ulong
            or float or double or decimal or Guid or DateTime or DateTimeOffset or TimeSpan or Enum)
            => RedactObject(o, value),
        SequenceValue seq => new SequenceValue(seq.Elements.Select(RedactValue)),
        StructureValue st => new StructureValue(st.Properties.Select(p => new LogEventProperty(p.Name, RedactValue(p.Value))), st.TypeTag),
        DictionaryValue d => new DictionaryValue(d.Elements.Select(e => KeyValuePair.Create((ScalarValue)RedactValue(e.Key), RedactValue(e.Value)))),
        _ => value,
    };

    private static LogEventPropertyValue RedactObject(object o, LogEventPropertyValue original)
    {
        try
        {
            var text = o.ToString();
            return SecretRedactor.Redact(text) is { } r && r != text ? new ScalarValue(r) : original;
        }
        catch (Exception)
        {
            // A throwing ToString must not break logging, and its text cannot be inspected: log only the type.
            return new ScalarValue(o.GetType().FullName);
        }
    }

    private static Exception? RedactException(Exception? exception)
    {
        if (exception is null)
        {
            return null;
        }

        var text = exception.ToString();
        var redacted = SecretRedactor.Redact(text)!;
        if (redacted == text && !HasData(exception))
        {
            return exception;
        }

        return new RedactedLoggedException(exception.GetType().FullName ?? exception.GetType().Name, SecretRedactor.Redact(exception.Message)!, redacted);
    }

    private static bool HasData(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e.Data.Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Stand-in for an exception whose text carried a secret: same type name and redacted text, no Data, no inner.</summary>
    private sealed class RedactedLoggedException(string typeName, string message, string fullText) : Exception(message)
    {
        public override string ToString() => fullText;

        public string OriginalType { get; } = typeName;
    }
}

using System.Text;

namespace DqixAvalonia.Services;

/// <summary>Small streaming RFC 4180 CSV reader used only for existing catalog exports.</summary>
public sealed class CsvReader : IDisposable
{
    private readonly StreamReader _reader;
    private readonly StringBuilder _field = new();
    private bool _endOfStream;

    public CsvReader(string path)
    {
        _reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 64 * 1024);
    }

    public string[]? ReadRow()
    {
        if (_endOfStream)
        {
            return null;
        }

        var row = new List<string>(16);
        _field.Clear();
        var inQuotes = false;
        var any = false;

        while (true)
        {
            var value = _reader.Read();
            if (value < 0)
            {
                _endOfStream = true;
                if (!any && row.Count == 0 && _field.Length == 0)
                {
                    return null;
                }

                row.Add(_field.ToString());
                return row.ToArray();
            }

            any = true;
            var c = (char)value;
            if (inQuotes)
            {
                if (c == '"')
                {
                    var next = _reader.Peek();
                    if (next == '"')
                    {
                        _reader.Read();
                        _field.Append('"');
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    _field.Append(c);
                }

                continue;
            }

            switch (c)
            {
                case '"' when _field.Length == 0:
                    inQuotes = true;
                    break;
                case ',':
                    row.Add(_field.ToString());
                    _field.Clear();
                    break;
                case '\r':
                    if (_reader.Peek() == '\n')
                    {
                        _reader.Read();
                    }

                    row.Add(_field.ToString());
                    return row.ToArray();
                case '\n':
                    row.Add(_field.ToString());
                    return row.ToArray();
                default:
                    _field.Append(c);
                    break;
            }
        }
    }

    public void Dispose() => _reader.Dispose();
}

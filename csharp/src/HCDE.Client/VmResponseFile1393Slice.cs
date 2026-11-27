using System.Text;

namespace HCDE.Client;

/// <summary>Response-file expansion and tokenization from m_misc.cpp, chunk 1393.</summary>
public static class VmResponseFile1393Slice
{
    public const int ExpansionLimit = 100;

    // arguments[0] is the executable name and is never expanded.
    public static string[] Expand(IReadOnlyList<string> arguments,
        Func<string, string?> readResponseFile, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(readResponseFile);
        ArgumentNullException.ThrowIfNull(log);
        var result = arguments.ToList();
        int added = 0;
        int index = 1;
        while (index < result.Count)
        {
            if (!result[index].StartsWith('@'))
            {
                index++;
                continue;
            }

            string path = result[index][1..];
            string[] replacement = Array.Empty<string>();
            if (added < ExpansionLimit)
            {
                string? contents = readResponseFile(path);
                if (contents is null)
                {
                    log($"No such response file ({path})!");
                }
                else
                {
                    log($"Found response file {path}!");
                    // Native C strings stop at the first NUL, before comment removal.
                    int nul = contents.IndexOf('\0');
                    if (nul >= 0) contents = contents[..nul];
                    string uncommented = VmMiscResponseUncomment.Uncomment(contents,
                        VmMiscResponseUncomment.UncommentFlags.SkipEmpty |
                        VmMiscResponseUncomment.UncommentFlags.StripWhitespace);
                    replacement = ParseCommandLine(uncommented);
                }
            }
            else
            {
                log($"Ignored response file {path}.");
            }

            result.RemoveAt(index);
            if (replacement.Length > 0)
            {
                result.InsertRange(index, replacement);
                added++;
                if (added == ExpansionLimit)
                    log($"Response file limit of {ExpansionLimit} hit.");
            }
            // Stay at the insertion point so nested response files expand in order.
        }

        if (added > 0)
        {
            log($"Added {added} response file{(added > 1 ? "s" : "")}, now have {result.Count} command-line args:");
            for (int i = 1; i < result.Count; i++)
                log(result[i]);
        }
        return result.ToArray();
    }

    public static string[] ParseCommandLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tokens = new List<string>();
        int index = 0;
        while (index < text.Length && text[index] != '\0')
        {
            while (index < text.Length && text[index] != '\0' && text[index] <= ' ')
                index++;
            if (index == text.Length || text[index] == '\0')
                break;

            if (text[index] == '"')
            {
                index++;
                var token = new StringBuilder();
                while (index < text.Length && text[index] != '\0')
                {
                    char next = text[index++];
                    if (next == '\\' && index < text.Length && text[index] == '"')
                    {
                        token.Append('"');
                        index++;
                    }
                    else if (next == '"')
                    {
                        break;
                    }
                    else
                    {
                        token.Append(next);
                    }
                }
                tokens.Add(token.ToString());
            }
            else
            {
                int start = index++;
                while (index < text.Length && text[index] != '\0' &&
                    text[index] > ' ' && text[index] != '"')
                    index++;
                tokens.Add(text[start..index]);
            }
        }
        return tokens.ToArray();
    }

    public static string? ReadFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Length == 0) return null;
        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null; // Expand reports native file-open failures and continues.
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}

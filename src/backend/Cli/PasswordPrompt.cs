using System.Text;

namespace SirketKarnesi.Cli;

/// <summary>Asks for a password; null when nobody can be asked.</summary>
public interface IPasswordPrompt
{
    string? Ask();
}

/// <summary>Reads twice from the terminal without showing a character. No terminal: no prompt.</summary>
internal sealed class ConsolePrompt : IPasswordPrompt
{
    public string? Ask()
    {
        if (Console.IsInputRedirected)
        {
            return null;
        }

        var first = Read("Password: ");
        var second = Read("Repeat the password: ");
        if (first != second)
        {
            Console.Error.WriteLine("The two entries differ.");
            return null;
        }

        return first;
    }

    private static string Read(string label)
    {
        Console.Error.Write(label);
        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.Error.WriteLine();
                return text.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0)
                {
                    text.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                text.Append(key.KeyChar);
            }
        }
    }
}

namespace TalentScout.Api.Features.Administration;

public static class HashPasswordCommand
{
    public const string Name = "hash-password";

    public static int Run(TextReader input, TextWriter output, TextWriter error, bool interactive)
    {
        var password = Read(input, error, interactive, "Administrator password: ");
        if (password.Length < AdminPasswordHasher.MinimumPasswordLength)
        {
            error.WriteLine($"Password must contain at least {AdminPasswordHasher.MinimumPasswordLength} characters.");
            return 1;
        }

        if (interactive && Read(input, error, interactive, "Repeat password: ") != password)
        {
            error.WriteLine("Passwords do not match.");
            return 1;
        }

        output.WriteLine(AdminPasswordHasher.Hash(password));
        return 0;
    }

    private static string Read(TextReader input, TextWriter error, bool interactive, string prompt)
    {
        if (!interactive)
            return input.ReadLine() ?? "";

        error.Write(prompt);
        var password = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
                break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (password.Length > 0)
                    password.Length--;
            }
            else if (!char.IsControl(key.KeyChar))
                password.Append(key.KeyChar);
        }

        error.WriteLine();
        return password.ToString();
    }
}
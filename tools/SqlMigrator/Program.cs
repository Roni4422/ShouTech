using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

class Program
{
    static async Task<int> Main(string[] args)
    {
        var cfgPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "cfg", "appset.json");
        string conn = "Server=localhost;Database=SHOUTECH_MST;User Id=sa;Password=YourStrong!Pass;";
        try
        {
            if (File.Exists(cfgPath))
            {
                var txt = File.ReadAllText(cfgPath);
                var key = "\"DefaultConnection\"";
                var idx = txt.IndexOf(key);
                if (idx >= 0)
                {
                    var start = txt.IndexOf(':', idx) + 1;
                    var line = txt.Substring(start, Math.Min(1024, txt.Length - start));
                    var firstQuote = line.IndexOf('"');
                    var secondQuote = line.IndexOf('"', firstQuote + 1);
                    if (firstQuote >= 0 && secondQuote > firstQuote)
                    {
                        conn = line.Substring(firstQuote + 1, secondQuote - firstQuote -1);
                    }
                }
            }
        }
        catch { }

        // Find repository root by walking up until dba folder is found
        string cwd = AppContext.BaseDirectory;
        var dir = new DirectoryInfo(cwd);
        string migrPath = null;
        for (int i = 0; i < 10 && dir != null; i++)
        {
            var candidate = Path.Combine(dir.FullName, "dba", "mig");
            if (Directory.Exists(candidate))
            {
                migrPath = candidate;
                break;
            }
            dir = dir.Parent;
        }
        if (migrPath == null)
        {
            Console.Error.WriteLine("Migrations folder not found in repository tree (looked for dba/mig).");
            return 2;
        }

        var files = Directory.GetFiles(migrPath, "*.sql");
        Array.Sort(files);

        Console.WriteLine($"Connecting to: {conn}");

        try
        {
            using var connObj = new SqlConnection(conn);
            await connObj.OpenAsync();
            Console.WriteLine("Connected.");

            foreach (var f in files)
            {
                Console.WriteLine($"Applying {Path.GetFileName(f)}...");
                var sql = File.ReadAllText(f);
                using var cmd = connObj.CreateCommand();
                cmd.CommandTimeout = 600;
                cmd.CommandText = sql;
                await cmd.ExecuteNonQueryAsync();
                Console.WriteLine("OK");
            }

            Console.WriteLine("All migrations applied.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Migration failed: " + ex.Message);
            return 1;
        }
    }
}

using System.CommandLine;

using Summerdawn.Evelyn.Database;
using Summerdawn.Evelyn.Importer;

string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

Option<DirectoryInfo> exportDirOption = new("--export-dir")
{
    Description = "Root export directory (default: %LOCALAPPDATA%\\Summerdawn.ai\\Evelyn\\Export).",
    DefaultValueFactory = _ => new DirectoryInfo(Path.Combine(localAppData, "Summerdawn.ai", "Evelyn", "Export")),
};

Option<string> dbPathOption = new("--db-path")
{
    Description = "Path to the SQLite database file (default: %LOCALAPPDATA%\\Summerdawn.ai\\Evelyn\\evelyn.db).",
    DefaultValueFactory = _ => Path.Combine(localAppData, "Summerdawn.ai", "Evelyn", "evelyn.db"),
};

RootCommand rootCommand = new("Imports Evelyn export data into the local SQLite database.")
{
    exportDirOption,
    dbPathOption,
};

rootCommand.SetAction(async (parseResult, ct) =>
{
    DirectoryInfo exportDir = parseResult.GetValue(exportDirOption)!;
    string dbPath = parseResult.GetValue(dbPathOption)!;

    Console.WriteLine($"Database : {dbPath}");
    Console.WriteLine($"Export   : {exportDir.FullName}");
    Console.WriteLine();

    EvelynDatabase database = new(dbPath);
    Console.Write("Initializing schema... ");
    await database.InitializeAsync(ct);
    Console.WriteLine("done.\n");

    await new ImportOrchestrator(database, exportDir.FullName).RunAsync(ct);
});

return await rootCommand.Parse(args).InvokeAsync();

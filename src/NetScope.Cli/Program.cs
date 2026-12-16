using System.Text;
using NetScope.Cli;

InteractiveMenu.EnsureUtf8();
var runner = new CliRunner();
return await runner.RunAsync(args);

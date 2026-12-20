using System.Globalization;
using Microsoft.Extensions.Configuration;
using SirketKarnesi.Cli;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

var configuration = new ConfigurationBuilder()
    .AddUserSecrets<CliApp>(optional: true)
    .AddEnvironmentVariables()
    .Build();
return await CliApp.RunAsync(args, configuration, Console.Out, Console.Error, CancellationToken.None);

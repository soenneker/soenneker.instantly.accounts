using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Soenneker.Instantly.Accounts.Tests;

public sealed class LoggingConfigurationTests
{
    [Test]
    public void Log_flag_keeps_configuration_binder_validation()
    {
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        foreach (string? value in new string?[] { null, "true", "FALSE", " True ", "", "invalid" })
        {
            config["Instantly:LogEnabled"] = value;
            // The source-generated binder treats empty and missing values as the default.
            bool valid = value != "invalid";
            try
            {
                _ = new InstantlyAccountsUtil(null!, NullLogger<InstantlyAccountsUtil>.Instance, config);
            }
            catch (InvalidOperationException) when (!valid)
            {
                continue;
            }

            if (!valid)
                throw new InvalidOperationException("Expected invalid logging configuration to be rejected.");
        }
    }
}

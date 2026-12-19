using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;

namespace SPC.Web.Security;

internal static class WebDataProtectionExtensions
{
    private const string KeyRingPath = "Security:DataProtection:KeyRingPath";

    internal static void AddWebDataProtection(this IServiceCollection services)
    {
        services.AddDataProtection();

        // Resolve final hosting configuration; an unset path retains the framework defaults.
        services.AddOptions<DataProtectionOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            if (!string.IsNullOrWhiteSpace(configuration[KeyRingPath]))
            {
                options.ApplicationDiscriminator = "SPC.Web";
            }
        });
        services.AddOptions<KeyManagementOptions>().Configure<IConfiguration, ILoggerFactory>((options, configuration, loggerFactory) =>
        {
            if (configuration[KeyRingPath] is not { } path || string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (!Path.IsPathFullyQualified(path))
            {
                throw new InvalidOperationException("Security:DataProtection:KeyRingPath must be an absolute directory path.");
            }

            options.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(path), loggerFactory);
        });
    }
}

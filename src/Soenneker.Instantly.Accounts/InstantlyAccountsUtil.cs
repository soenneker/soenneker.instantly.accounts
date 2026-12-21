using System;
using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Kiota.Abstractions;
using Microsoft.Extensions.Logging;
using Soenneker.Instantly.Accounts.Abstract;
using Soenneker.Instantly.ClientUtil.Abstract;
using System.Threading.Tasks;
using System.Threading;
using Soenneker.Extensions.ValueTask;
using Soenneker.Instantly.OpenApiClient;
using Soenneker.Instantly.OpenApiClient.Api.V2.Accounts;
using Soenneker.Instantly.OpenApiClient.Models;

namespace Soenneker.Instantly.Accounts;

/// <inheritdoc cref="IInstantlyAccountsUtil" />
public sealed class InstantlyAccountsUtil : IInstantlyAccountsUtil
{
    private readonly IInstantlyOpenApiClientUtil _instantlyOpenApiClientUtil;
    private readonly ILogger<InstantlyAccountsUtil> _logger;
    private readonly bool _log;

    public InstantlyAccountsUtil(IInstantlyOpenApiClientUtil instantlyOpenApiClientUtil, ILogger<InstantlyAccountsUtil> logger, IConfiguration config)
    {
        _instantlyOpenApiClientUtil = instantlyOpenApiClientUtil;
        _logger = logger;
        string? value = config["Instantly:LogEnabled"];
        _log = bool.TryParse(value, out bool enabled) ? enabled : config.GetValue<bool>("Instantly:LogEnabled");
    }

    public async ValueTask<ListAccount200Response?> GetList(int? limit = null, DateTimeOffset? skip = null, CancellationToken cancellationToken = default)
    {
        if (_log)
            _logger.LogDebug("Getting accounts from Instantly...");

        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken)
                                                                         .NoSync();

        var accounts = client.Api.V2.Accounts;
        if ((limit is null or 10) && skip is null)
            return await accounts.GetAsync(static config => config.QueryParameters.Limit = 10, cancellationToken);

        string? startingAfter = skip?.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
        return await accounts.GetAsync(ConfigureList(limit ?? 10, startingAfter), cancellationToken);
    }

    private static Action<RequestConfiguration<AccountsRequestBuilder.AccountsRequestBuilderGetQueryParameters>>
        ConfigureList(int limit, string? startingAfter) => config =>
    {
        config.QueryParameters.Limit = limit;
        if (startingAfter != null)
            config.QueryParameters.StartingAfter = startingAfter;
    };

    public async ValueTask<ListAccount200Response> GetAllAccounts(DateTimeOffset? startingAfter = null, CancellationToken cancellationToken = default)
    {
        var result = new ListAccount200Response();
        const int batchSize = 100;
        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();
        var accounts = client.Api.V2.Accounts;
        Action<RequestConfiguration<AccountsRequestBuilder.AccountsRequestBuilderGetQueryParameters>> configurePage = config =>
        {
            config.QueryParameters.Limit = batchSize;

            if (startingAfter != null)
            {
                config.QueryParameters.StartingAfter = startingAfter.Value.ToUniversalTime()
                                                                    .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
            }
        };

        while (true)
        {
            ListAccount200Response? response = await accounts.GetAsync(configurePage, cancellationToken);

            if (response?.Items == null)
            {
                break;
            }

            if (result.Items == null) result.Items = response.Items;
            else result.Items.AddRange(response.Items);

            if (response.Items.Count < batchSize)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(response.NextStartingAfter))
                break;

            DateTimeOffset nextStartingAfter = DateTimeOffset.Parse(response.NextStartingAfter, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

            if (startingAfter.HasValue && nextStartingAfter == startingAfter.Value)
                throw new InvalidOperationException("Instantly returned a repeated accounts pagination cursor.");

            startingAfter = nextStartingAfter;
        }

        result.Items ??= [];
        return result;
    }
}

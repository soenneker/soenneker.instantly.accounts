using System;
using System.Globalization;
using Microsoft.Extensions.Configuration;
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
        _log = config.GetValue<bool>("Instantly:LogEnabled");
    }

    public async ValueTask<ListAccount200Response?> GetList(int? limit = null, DateTimeOffset? skip = null, CancellationToken cancellationToken = default)
    {
        if (_log)
            _logger.LogDebug("Getting accounts from Instantly...");

        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken)
                                                                         .NoSync();

        return await client.Api.V2.Accounts.GetAsync(config =>
        {
            config.QueryParameters.Limit = limit ?? 10;

            if (skip.HasValue)
            {
                config.QueryParameters.StartingAfter = skip.Value.ToUniversalTime()
                                                           .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
            }
        }, cancellationToken);
    }

    public async ValueTask<ListAccount200Response> GetAllAccounts(DateTimeOffset? startingAfter = null, CancellationToken cancellationToken = default)
    {
        var result = new ListAccount200Response();
        const int batchSize = 100;
        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();
        var accounts = client.Api.V2.Accounts;
        while (true)
        {
            ListAccount200Response? response = await accounts.GetAsync(config =>
            {
                config.QueryParameters.Limit = batchSize;

                if (startingAfter != null)
                {
                    config.QueryParameters.StartingAfter = startingAfter.Value.ToUniversalTime()
                                                                        .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
                }
            }, cancellationToken);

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

            if (startingAfter.HasValue && nextStartingAfter.ToUniversalTime() == startingAfter.Value.ToUniversalTime())
                throw new InvalidOperationException("Instantly returned a repeated accounts pagination cursor.");

            startingAfter = nextStartingAfter;
        }

        result.Items ??= [];
        return result;
    }
}

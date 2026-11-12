using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;

/// <summary>
/// Opens sessions on ISPConfig servers. The only way to the network is the client the host's
/// <see cref="IPanelTransport"/> creates; the gateway never builds an <see cref="HttpClient"/> of its own.
/// </summary>
internal sealed class IspConfigGateway : IIspConfigGateway
{
    /// <summary>The host's door to the network: every request is sent on a client it creates.</summary>
    private readonly IPanelTransport _transport;

    /// <summary>The clock the sign out limit runs on.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Sends the requests and reads the bodies, with the deadlines running on the same clock.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>
    /// Structured logger; it never receives a credential, a session id, a name or a panel sentence.
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the gateway.</summary>
    /// <param name="transport">The host's transport, the only source of HTTP clients.</param>
    /// <param name="timeProvider">The clock the deadlines and the sign out limit run on.</param>
    /// <param name="logger">Structured logger.</param>
    public IspConfigGateway(IPanelTransport transport, TimeProvider timeProvider, ILogger logger)
    {
        _transport = transport;
        _timeProvider = timeProvider;
        _pluginHttp = new PluginHttp(timeProvider);
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<IIspConfigSession> OpenSessionAsync(PanelServerConnection server, CancellationToken ct)
    {
        var endpoint = IspConfigEndpoint.TryCreate(server) ?? throw new IspConfigNotConfiguredException();
        var rpc = new IspConfigRpc(_transport.CreateClient(server), endpoint, _pluginHttp, _logger);
        try
        {
            var envelope = await rpc.CallAsync(IspConfigMethods.Login, endpoint.CreateLoginArguments(), ct);
            var sessionId = envelope.Fault switch
            {
                IspConfigFault.None => IspConfigJson.ReadText(envelope.Response),
                IspConfigFault.LoginFailed or IspConfigFault.PermissionDenied
                    => throw new IspConfigAccessRejectedException(),
                _ => throw new IspConfigApiException(IspConfigFailure.UnrecognisedFault),
            };

            // The id goes back into a request body, so one the panel made that cannot be written there is not a
            // session id.
            if (!IspConfigInputRules.IsSendable(sessionId))
            {
                throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
            }

            return new IspConfigSession(rpc, endpoint.BaseAddress.ToString(), sessionId, _timeProvider, _logger);
        }
        catch
        {
            // The session owns the rpc once it is returned, so only the failure path disposes it here.
            rpc.Dispose();
            throw;
        }
    }
}

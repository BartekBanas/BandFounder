using BandFounder.Api;
using BandFounder.Api.Controllers;
using BandFounder.Application.Services;
using BandFounder.Application.Services.Email;
using BandFounder.Infrastructure.Spotify.Dto;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Api.Tests;

public class SpotifyAuthorizationTests
{
    [TestCase("https://app.example.org", "Production")]
    [TestCase("http://127.0.0.1:3000", "Development")]
    public async Task ExchangeRequiresSingleUseStateFromSameUserAndSession(string origin, string environment)
    {
        var env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(environment);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var flow = new SpotifyAuthorization(cache, Options.Create(new EmailOptions { FrontendBaseUrl = origin }), env);
        var user = Guid.NewGuid();
        var auth = Substitute.For<IAuthenticationService>();
        auth.GetUserId().Returns(user);
        var service = Substitute.For<ISpotifyConnectionService>();
        var controller = new SpotifyBrokerController(service, auth)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.Request.Headers.Authorization = "Bearer session";
        var query = QueryHelpers.ParseQuery(new Uri(flow.Begin(user, "Bearer session", "app")).Query);
        var state = query["state"].ToString();
        var redirect = origin + "/spotifyConnection/callback/";
        Assert.That(query["redirect_uri"].ToString(), Is.EqualTo(redirect));
        Assert.That(state, Is.Not.Empty);
        Assert.That(flow.Consume(Guid.NewGuid(), "Bearer session", state), Is.Null);
        Assert.That(flow.Consume(user, "Bearer other", state), Is.Null);
        foreach (var invalid in new[] { null, "", "wrong" })
            Assert.That(await controller.ConnectToSpotify(new(invalid, "code"), flow), Is.TypeOf<BadRequestObjectResult>());
        Assert.That(service.ReceivedCalls(), Is.Empty);

        Assert.That(await controller.ConnectToSpotify(new(state, "code"), flow), Is.TypeOf<OkResult>());
        Assert.That(await controller.ConnectToSpotify(new(state, "code"), flow), Is.TypeOf<BadRequestObjectResult>());
        var declined = QueryHelpers.ParseQuery(new Uri(flow.Begin(user, "Bearer session", "app")).Query)["state"].ToString();
        Assert.That(declined, Is.Not.EqualTo(state));
        Assert.That(await controller.ConnectToSpotify(new(declined, null), flow), Is.TypeOf<NoContentResult>());
        Assert.That(flow.Consume(user, "Bearer session", declined), Is.Null);
        await service.Received(1).LinkAccountToSpotify(Arg.Is<SpotifyConnectionDto>(
            dto => dto.AuthorizationCode == "code" && dto.BaseFrontendAppUrl == redirect), user);
        Assert.That(service.ReceivedCalls().Count(), Is.EqualTo(1));
    }
}

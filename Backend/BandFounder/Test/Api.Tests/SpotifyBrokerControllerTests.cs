using BandFounder.Api.Controllers;
using BandFounder.Application.Services;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Api.Tests;

public class SpotifyBrokerControllerTests
{
    [TestCase("artists", true)]
    [TestCase("tracks", true)]
    [TestCase("followed", true)]
    [TestCase("artists", false)]
    [TestCase("tracks", false)]
    [TestCase("followed", false)]
    public async Task OnlyOwnerCanReadListeningData(string resource, bool isOwner)
    {
        var owner = Guid.NewGuid();
        var auth = Substitute.For<IAuthenticationService>();
        auth.GetUserId().Returns(isOwner ? owner : Guid.NewGuid());
        var service = Substitute.For<ISpotifyConnectionService>();
        service.GetTopArtistsAsync(owner, Arg.Any<int>(), Arg.Any<string>()).Returns([]);
        service.GetTopTracksAsync(owner, Arg.Any<int>(), Arg.Any<string>()).Returns([]);
        service.GetFollowedArtistsAsync(owner).Returns([]);
        var controller = new SpotifyBrokerController(service, auth);

        var result = resource switch
        {
            "artists" => await controller.GetUsersSpotifyTopArtists(owner),
            "tracks" => await controller.GetUsersSpotifyTopTracks(owner),
            _ => await controller.GetUsersSpotifyFollowedArtists(owner)
        };

        Assert.That(result, Is.TypeOf(isOwner ? typeof(OkObjectResult) : typeof(ForbidResult)));
        Assert.That(service.ReceivedCalls().Count(), Is.EqualTo(isOwner ? 1 : 0));
    }
}

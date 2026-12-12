using CmSecurityService.Calls;
using CmSecurityService.Forwarding;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.EntityFrameworkCore;
using CmSecurityService.Data;
namespace CmSecurityService.Tests;


public class TransportForwardingServiceTests
{


    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }
    private sealed class StubTransportClient : ITransportServiceClient
    {
        public List<TransportRoadClosurePayload> CreateRequests { get; } = new();
        public List<TransportRoadClosureUpdatePayload> UpdateRequests { get; } = new();

        public Task<TransportRoadClosureResult> SendRoadClosureAsync(
            TransportRoadClosurePayload payload,
            CancellationToken cancellationToken = default)
        {
            CreateRequests.Add(payload);
            return Task.FromResult(new TransportRoadClosureResult(
                true,
                201,
                payload.ExternalId,
                "{\"id\": 42}"));
        }

    public List<int> UpdatedIds { get; } = new();

        public Task<TransportRoadClosureResult> SendRoadClosureUpdateAsync(
            int transportRoadClosureId,
            TransportRoadClosureUpdatePayload payload,
            string externalId,
            CancellationToken cancellationToken = default)
        {   
            UpdatedIds.Add(transportRoadClosureId);
            UpdateRequests.Add(payload);
            return Task.FromResult(new TransportRoadClosureResult(
                true,
                200,
                externalId,
                "{}"));
}
    }

    [Fact]
    public async Task CreateUpdateAndResolve_UseSeparatePayloadsAndExpectedStatuses()
    {
        var callId = Guid.Parse("11111111-1111-1111-1111-000000000001");
        var calls = new InMemoryCallQueryService();
        var transport = new StubTransportClient();
        var service = new TransportForwardingService(
            calls,
            transport,
            CreateDb(),
        NullLogger<TransportForwardingService>.Instance);
        var request = new RoadClosureForwardingRequest
        {
            Address = new CmSecurityService.Vehicles.Address
            {
                StreetNumber = "100",
                StreetName = "King Street North",
                City = "Waterloo",
                PostalCode = "N2J 2X3"
            },
            Title = "Road closure",
            Description = "Road closed for an emergency response."
        };

        var created = await service.CreateRoadClosureAsync(callId, request);
        var updated = await service.UpdateRoadClosureAsync(callId, request);
        var resolved = await service.ResolveRoadClosureAsync(callId, request);

        Assert.NotNull(created);
        Assert.NotNull(updated);
        Assert.NotNull(resolved);
        Assert.Equal(1, transport.CreateRequests.Count);
        Assert.Equal(2, transport.UpdateRequests.Count);

        Assert.Equal("active", transport.CreateRequests[0].Status);
        Assert.Equal("active", transport.UpdateRequests[0].Status);
        Assert.Equal("resolved", transport.UpdateRequests[1].Status);

        Assert.Equal($"SECURITY-{callId:N}", transport.CreateRequests[0].ExternalId);
        Assert.All(transport.UpdateRequests, item =>
        {
            Assert.Empty(item.AffectedSegments);
            Assert.Empty(item.RouteIds);
            Assert.Empty(item.StopIds);
            Assert.Empty(item.TripIds);
            Assert.Empty(item.VehicleIds);
        });
    }

    [Fact]
    public async Task CreateRoadClosure_WhenCallDoesNotExist_DoesNotCallTransport()
    {
        var transport = new StubTransportClient();
        var calls = new InMemoryCallQueryService();
        var service = new TransportForwardingService(
            calls,
            transport,
            CreateDb(),
    NullLogger<TransportForwardingService>.Instance);

        var result = await service.CreateRoadClosureAsync(
            Guid.NewGuid(),
            new RoadClosureForwardingRequest
            {
                Address = new CmSecurityService.Vehicles.Address(),
                Title = "Road closure",
                Description = "Test closure"
            });

        Assert.Null(result);
        Assert.Empty(transport.CreateRequests);
    }
}

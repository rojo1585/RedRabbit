using DotNet.Testcontainers.Builders;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace RedRabbit.Tests.Integration;



/// <summary>
/// Shared RabbitMQ container fixture for integration tests.
/// The container is started once and shared across all tests in the collection.
/// </summary>
/// <remarks>
/// The broker image defaults to <see cref="DefaultImage"/> and can be overridden with the
/// <c>REDRABBIT_TEST_RABBITMQ_IMAGE</c> environment variable (CI runs the suite against several
/// RabbitMQ versions this way).
/// </remarks>
public sealed class RabbitMqFixture : IAsyncLifetime
{
    public const string DefaultImage = "rabbitmq:3.13-management-alpine";
    public const string ImageEnvironmentVariable = "REDRABBIT_TEST_RABBITMQ_IMAGE";

    private const string TestUserName = "testuser";
    private const string TestPassword = "testpass";

    public static string Image { get; } =
        Environment.GetEnvironmentVariable(ImageEnvironmentVariable) is { Length: > 0 } image ? image : DefaultImage;

    private readonly RabbitMqContainer _container = new RabbitMqBuilder(Image)
     .WithUsername(TestUserName)
     .WithPassword(TestPassword)
     .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete"))
     .Build();

    public string HostName => _container.Hostname;
    public int Port => _container.GetMappedPublicPort(5672);
    public string UserName => TestUserName;
    public string Password => TestPassword;

    /// <summary>
    /// Creates a raw RabbitMQ connection for setup/teardown in tests
    /// (e.g., declaring queues, purging, etc.).
    /// </summary>
    public async Task<IConnection> CreateRawConnectionAsync()
    {
        var factory = new ConnectionFactory
        {
            HostName = HostName,
            Port = Port,
            UserName = UserName,
            Password = Password
        };
        return await factory.CreateConnectionAsync();
    }

    public Task InitializeAsync() => _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition(Name, DisableParallelization = true)]
public class RabbitMqCollection : ICollectionFixture<RabbitMqFixture>
{
    public const string Name = "RabbitMQ Integration";
}
using CodeDesignPlus.Net.Security.Abstractions;
using CodeDesignPlus.Net.Observability.Extensions;
using CodeDesignPlus.Net.Microservice.Commons.Application;
using CodeDesignPlus.Net.Microservice.Commons.EntryPoints.Rest.Middlewares;
using CodeDesignPlus.Net.Microservice.Commons.EntryPoints.Rest.Resources;
using CodeDesignPlus.Net.Microservice.Commons.EntryPoints.Rest.OpenApi;
using CodeDesignPlus.Net.Microservice.Commons.FluentValidation;
using CodeDesignPlus.Net.Microservice.Commons.HealthChecks;
using CodeDesignPlus.Net.Microservice.Commons.Mediation;
using CodeDesignPlus.Net.Redis.Cache.Extensions;
using CodeDesignPlus.Net.Vault.Extensions;
using NodaTime.Serialization.JsonNet;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Extensions;

var builder = WebApplication.CreateSlimBuilder(args);

Serilog.Debugging.SelfLog.Enable(Console.Error);

builder.Host.UseSerilog();

builder.Configuration.AddVault();

builder.Services
    .AddControllers()
    .AddNewtonsoftJson(options =>
    {
        options.SerializerSettings.ReferenceLoopHandling = Newtonsoft.Json.ReferenceLoopHandling.Error;
        options.SerializerSettings.ConfigureForNodaTime(DateTimeZoneProviders.Tzdb);
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddCors();
builder.Services.AddVault(builder.Configuration);
builder.Services.AddRedis(builder.Configuration);
builder.Services.AddMongo<CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Startup>(builder.Configuration);
builder.Services.AddObservability(builder.Configuration, builder.Environment);
builder.Services.AddLogger(builder.Configuration);
builder.Services.AddRabbitMQ<CodeDesignPlus.Net.Microservice.Notification.Domain.Startup>(builder.Configuration);
builder.Services.AddServiceBus<CodeDesignPlus.Net.Microservice.Notification.Domain.Startup>(builder.Configuration);
builder.Services.AddMapster();
builder.Services.AddFluentValidation<CodeDesignPlus.Net.Microservice.Notification.Application.Startup>();
builder.Services.AddMediator(options =>
{
    options.ServiceLifetime = ServiceLifetime.Scoped;
    options.Assemblies = [typeof(CodeDesignPlus.Net.Microservice.Notification.Application.Startup)];
});
builder.Services.AddMediatorPipelines();
builder.Services.AddSecurity(builder.Configuration);

// El token de operación (OperatorAuthentication, pendings/796) solo para registrar y dar de baja el teléfono. Va después
// de AddSecurity porque reemplaza el esquema por defecto que pone el SDK.
builder.Services.AddOperatorAuthentication(builder.Configuration);

// La bandeja resuelve los roles del lector contra su copropiedad con IRoleDirectory, y el ultimo recurso
// de ese directorio -preguntarle a ms-users- vive en los clientes gRPC. Sin esta linea el directorio se
// queda sin ninguna fuente y devuelve vacio, que deniega: la bandeja sale en blanco para todo el mundo y
// no falla nada. Estaba solo en el entrypoint gRPC, y quien lee la bandeja es este.
builder.Services.AddGrpcClients(builder.Configuration);
builder.Services.AddCoreOpenApi<Program>(builder.Configuration);
builder.Services.AddCache(builder.Configuration);
builder.Services.AddResources<Program>(builder.Configuration);
builder.Services.AddHealthChecksServices();

// El registro del teléfono para la push (pendings/776). Usa el mismo IRoleDirectory que la bandeja.
builder.Services.AddPushNotifications(builder.Configuration);

var app = builder.Build();

app.UseCors(builder => builder
    .AllowAnyOrigin()
    .AllowAnyMethod()
    .AllowAnyHeader()
    // Sin esto el navegador no le deja leer al frontend en qué estado está la licencia (pendings/737).
    .WithExposedHeaders(LicenseHeaders.Status, LicenseHeaders.GraceEnds)
);

app.UseTraceContext();

app.UsePath();

app.UseLanguageMiddleware();
app.UseExceptionMiddleware();
app.UseHealthChecks();
app.UseCodeErrors();
app.UseCodeErrorsValidation();

app.UseCoreOpenApi();

app.UseHttpsRedirection();

app.UseAuth();

app.MapControllers().RequireAuthorization();

await app.RunAsync();

public partial class Program
{
    protected Program() { }
}

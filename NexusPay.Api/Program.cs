
using NexusPay.Api.Infratructures.Observability;
using NexusPay.Api.Middlewares;
using System.Net;
using System.Threading.RateLimiting;

namespace NexusPay.Api
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.

            builder.Services.AddControllers();
            builder.Services.AddSingleton<HttpTraceQueue>();
            builder.Services.AddHostedService<HttpTraceProcessorService>();
            builder.Services.AddScoped<IObservabilityTool, ObservabilityTool>();
            builder.Services.AddScoped<IHttpTraceRepository, InMemoryHttpTraceRepository>();
            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = (int)HttpStatusCode.TooManyRequests;

                options.OnRejected = async (context, cancellationToken) =>
                {
                    await context.HttpContext.Response.WriteAsync("Muitas requisições. Por favor, tente novamente mais tarde.", cancellationToken);
                };

                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                {
                    var remoteIpAddress = httpContext.Connection.RemoteIpAddress?.ToString();

                    if (string.IsNullOrEmpty(remoteIpAddress))
                    {
                        return RateLimitPartition.GetFixedWindowLimiter(
                         partitionKey: "blocked_no_ip",
                         factory: partition => new FixedWindowRateLimiterOptions
                         {
                             PermitLimit = 0,
                             Window = TimeSpan.FromMinutes(10),
                             QueueLimit = 0
                         });
                    }

                    return RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: remoteIpAddress,
                        factory: partition => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 10,
                            Window = TimeSpan.FromMinutes(10),
                            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                            QueueLimit = 0
                        });
                });
            });

            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI(options =>
                {
                    options.SwaggerEndpoint("/swagger/v1/swagger.json", "NexusPay API v1");
                    options.RoutePrefix = "swagger";
                });
            }
            
            app.UseMiddleware<RequestTimeLogging>();

            app.UseRateLimiter();

            app.UseHttpsRedirection();

            app.UseAuthorization();


            app.MapControllers();

            app.Run();
        }
    }
}

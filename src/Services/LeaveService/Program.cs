using HRMS.Services.LeaveService.Data;
using HRMS.Services.LeaveService.EventHandlers;
using HRMS.Services.LeaveService.Services;
using HRMS.Shared.Configuration;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplicationBuilder.CreateBuilder(args);

// Configure Logging
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .WriteTo.Seq(builder.Configuration["Seq:ServerUrl"] ?? "http://localhost:5341")
    .CreateLogger();

builder.Host.UseSerilog();

// Add Database
builder.Services.AddDbContext<LeaveDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Add Services
builder.Services.AddScoped<ILeaveBusinessService, LeaveBusinessService>();

// MassTransit Configuration
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<EmployeeCreatedEventHandler>();
    
    var settings = builder.Configuration.GetSection("RabbitMQ").Get<RabbitMqSettings>();
    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(settings?.Host ?? "localhost", settings?.Port ?? 5672, h =>
        {
            h.Username(settings?.Username ?? "guest");
            h.Password(settings?.Password ?? "guest");
        });

        cfg.ReceiveEndpoint("leave-service", e =>
        {
            e.ConfigureConsumer<EmployeeCreatedEventHandler>(context);
        });
    });
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "Leave Service", Version = "v1" });
});
builder.Services.AddCors(options => 
    options.AddDefaultPolicy(b => b.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

var app = builder.Build();

// Apply Migrations
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LeaveDbContext>();
    await db.Database.MigrateAsync();
    Log.Information("Leave database migrated successfully");
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors();
app.UseAuthorization();
app.MapControllers();

Log.Information("Leave Service starting...");
app.Run();

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Простейший endpoint проверки
app.MapGet("/", () => "🚕 TaxiBackend работает!");

app.Run();

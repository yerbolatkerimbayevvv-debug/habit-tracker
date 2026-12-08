using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using HabitTracker.Web.Data;
using HabitTracker.Web.Infrastructure;
using Microsoft.Extensions.WebEncoders;

// Точка входа приложения «Трекер привычек» (ASP.NET Core Razor Pages + ADO.NET + SQL Server).

var builder = WebApplication.CreateBuilder(args);

// Параметры подключения читаются из раздела "Database" файла appsettings.json
builder.Services.Configure<DbOptions>(builder.Configuration.GetSection("Database"));

builder.Services.AddHttpContextAccessor();

// Кириллица выводится в HTML как есть, а не в виде &#x...;
builder.Services.Configure<WebEncoderOptions>(options =>
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

// Сеанс пользователя хранится на сервере, в cookie лежит только его идентификатор
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = ".HabitTracker.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromHours(2);
});

// Слой доступа к данным
builder.Services.AddSingleton<Db>();
builder.Services.AddScoped<UserSession>();
builder.Services.AddScoped<HabitRepository>();
builder.Services.AddScoped<CatalogRepository>();
builder.Services.AddScoped<ReportRepository>();
builder.Services.AddScoped<SecurityRepository>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddScoped<AgentService>();
builder.Services.AddScoped<ScriptRunner>();

builder.Services
    .AddRazorPages()
    .AddMvcOptions(options =>
    {
        // Единая проверка «база установлена / пользователь вошёл / есть права» для всех страниц
        options.Filters.Add<AccessFilter>();

        // Сообщения проверки ввода — на русском языке
        options.ModelBindingMessageProvider.SetValueMustNotBeNullAccessor(_ => "Поле обязательно для заполнения.");
        options.ModelBindingMessageProvider.SetAttemptedValueIsInvalidAccessor((value, _) => $"Значение «{value}» недопустимо.");
        options.ModelBindingMessageProvider.SetValueIsInvalidAccessor(value => $"Значение «{value}» недопустимо.");
        options.ModelBindingMessageProvider.SetValueMustBeANumberAccessor(_ => "Введите число.");
        options.ModelBindingMessageProvider.SetMissingBindRequiredValueAccessor(_ => "Поле обязательно для заполнения.");
    });

var app = builder.Build();

// Русский формат дат и чисел
var culture = new CultureInfo("ru-RU");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

app.UseExceptionHandler("/Error");
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.MapRazorPages();

app.Run();

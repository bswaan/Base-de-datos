
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;
using MAJ_DB.Services;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// SERVICIOS MVC Y FILTROS
// ==========================================

builder.Services.AddControllersWithViews(options =>
{
    // Los filtros se obtienen mediante inyección de dependencias.
    options.Filters.Add(
        new ServiceFilterAttribute(typeof(BitacoraFilter)));

    options.Filters.Add(
        new ServiceFilterAttribute(typeof(PermisosFilter)));
});

builder.Services.AddHttpContextAccessor();

// Registrar filtros.
builder.Services.AddScoped<BitacoraFilter>();
builder.Services.AddScoped<PermisosFilter>();

// ==========================================
// SERVICIOS DE LA APLICACIÓN
// ==========================================

builder.Services.AddTransient<EmailService>();

builder.Services.AddScoped<OptimizacionService>();
builder.Services.AddScoped<ConexionServidorService>();
builder.Services.AddScoped<HealthScoreService>();
builder.Services.AddScoped<RespaldoService>();

// ==========================================
// AUTENTICACIÓN MEDIANTE COOKIES
// ==========================================

builder.Services.AddAuthentication(
    CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";

        // Página para usuarios autenticados sin permisos.
        options.AccessDeniedPath = "/Account/AccesoDenegado";

        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);

        options.SlidingExpiration = true;

        options.Cookie.HttpOnly = true;

        options.Cookie.SecurePolicy =
            CookieSecurePolicy.Always;

        options.Cookie.SameSite = SameSiteMode.Lax;

        options.Cookie.Name = "MAJ_DB.Auth";

        options.Events.OnValidatePrincipal = SesionUsuario.Validar;
    });

// ==========================================
// CONEXIÓN CON SQL SERVER
// ==========================================

builder.Services.AddDbContext<MAJDBContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("ConexionMAJ_DB")));

// ==========================================
// CONSTRUIR APLICACIÓN
// ==========================================
builder.Services.AddMemoryCache();
var app = builder.Build();

// ==========================================
// CONFIGURACIÓN HTTP
// ==========================================

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

// Autenticación antes de autorización.
app.UseAuthentication();

app.UseAuthorization();

app.MapStaticAssets();


app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Inicio}/{id?}")
    .WithStaticAssets();

// ==========================================
// INICIAR APLICACIÓN
// ==========================================

app.Run();

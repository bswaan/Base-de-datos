
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using MAJ_DB.Models.Data;
using MAJ_DB.Services;

var builder = WebApplication.CreateBuilder(args);

// Registrar servicios.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<BitacoraFilter>();
    options.Filters.Add<PermisosFilter>();
});
builder.Services.AddHttpContextAccessor();

builder.Services.AddTransient<EmailService>();

// Configurar autenticación mediante cookies.
builder.Services.AddAuthentication(
    CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";

        // Duración de la sesión.
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);

        // Renovar la sesión mientras exista actividad.
        options.SlidingExpiration = true;

        // Configuración de seguridad de la cookie.
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy =
            CookieSecurePolicy.Always;

        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.Name = "MAJ_DB.Auth";

        // Unidad 6: validar estado y roles del usuario.
        options.Events.OnValidatePrincipal = SesionUsuario.Validar;
    });

// Registrar conexión con SQL Server.
builder.Services.AddDbContext<MAJDBContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("ConexionMAJ_DB")));

builder.Services.AddScoped<OptimizacionService>();
builder.Services.AddScoped<ConexionServidorService>();
builder.Services.AddScoped<HealthScoreService>();
builder.Services.AddScoped<RespaldoService>();
// Construir la aplicación.
var app = builder.Build();

// Configurar el pipeline HTTP.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

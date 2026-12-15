using Meth.Data;
using Meth.Data.Seeding;
using Meth.Identity;
using Meth.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Meth
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var provisionAdmin = args.Length > 0 && args[0] == "--provision-admin";
            var provisionTeacher = args.Length > 0 && args[0] == "--provision-teacher";
            var seedExamples = args.Length > 0 && args[0] == "--seed-examples";
            if (provisionTeacher && (args.Length < 2 || args[1].StartsWith("--")))
            {
                Console.Error.WriteLine("Usage: --provision-teacher <email>");
                Environment.ExitCode = 1;
                return;
            }

            var configurationArgs = provisionTeacher ? args[2..] : provisionAdmin || seedExamples ? args[1..] : args;
            var builder = WebApplication.CreateBuilder(configurationArgs);

            // Add services to the container.
            var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
            builder.Services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(connectionString));
            builder.Services.AddDatabaseDeveloperPageExceptionFilter();

            builder.Services.AddDefaultIdentity<ApplicationUser>(options => options.SignIn.RequireConfirmedAccount = true)
                .AddRoles<ApplicationRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            builder.Services.AddRazorPages();
            builder.Services.AddScoped<AttemptService>();
            builder.Services.AddScoped<TestCatalogueService>();
            builder.Services.AddScoped<StudentAccessService>();
            builder.Services.AddScoped<ClassAssignmentService>();
            builder.Services.AddScoped<StudentRegistrationService>();

            var app = builder.Build();

            if (seedExamples)
            {
                await using (app)
                {
                    await using var scope = app.Services.CreateAsyncScope();
                    try
                    {
                        Console.WriteLine(await ExampleContentSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()));
                    }
                    catch (InvalidOperationException exception)
                    {
                        Console.Error.WriteLine(exception.Message);
                        Environment.ExitCode = 1;
                    }
                }
                return;
            }

            if (provisionAdmin || provisionTeacher)
            {
                await using (app)
                {
                    await using var scope = app.Services.CreateAsyncScope();
                    try
                    {
                        await IdentityBootstrap.EnsureRolesAsync(scope.ServiceProvider);
                        if (provisionTeacher)
                        {
                            Console.WriteLine(await IdentityBootstrap.ProvisionTeacherAsync(scope.ServiceProvider, args[1]));
                        }
                        else
                        {
                            await IdentityBootstrap.ProvisionAdminAsync(scope.ServiceProvider, app.Configuration);
                            Console.WriteLine("Identity roles and admin account are ready.");
                        }
                    }
                    catch (InvalidOperationException exception)
                    {
                        Console.Error.WriteLine(exception.Message);
                        Environment.ExitCode = 1;
                    }
                }
                return;
            }

            await using (var scope = app.Services.CreateAsyncScope())
            {
                await IdentityBootstrap.EnsureRolesAsync(scope.ServiceProvider);
            }

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.UseMigrationsEndPoint();
            }
            else
            {
                app.UseExceptionHandler("/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();

            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapStaticAssets();
            app.MapRazorPages()
               .WithStaticAssets();

            await app.RunAsync();
        }
    }
}

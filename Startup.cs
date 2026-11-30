using System;
using System.Net.Http;
using ConplementAG.CopsController.Services;
using k8s;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ConplementAG.CopsController
{
    public class Startup
    {
        public Startup(IConfiguration configuration)
        {
            Configuration = configuration;
        }

        public IConfiguration Configuration { get; }

        // This method gets called by the runtime. Use this method to add services to the container.
        public void ConfigureServices(IServiceCollection services)
        {
            services.AddControllers().AddNewtonsoftJson();

            // CopsTraefikSiteShieldMiddleware sync
            services.Configure<SiteShieldOptions>(Configuration.GetSection(SiteShieldOptions.SectionName));

            services.AddHttpClient(AkamaiSiteShieldClient.HttpClientName)
                .ConfigureHttpClient((serviceProvider, client) =>
                {
                    client.Timeout = TimeSpan.FromSeconds(serviceProvider.GetRequiredService<IOptions<SiteShieldOptions>>().Value.RequestTimeoutSeconds);
                })
                // EdgeGrid signatures are valid for one hop only, a redirect would have to be signed again
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

            // Resolved lazily with the first siteshield request: in-cluster configuration inside the pod, kubeconfig
            // fallback when running locally (telepresence). The CopsNamespace sync never touches it.
            services.AddSingleton<IKubernetes>(_ => new Kubernetes(KubernetesClientConfiguration.BuildDefaultConfig()));
            services.AddSingleton<IKubernetesSecretReader, KubernetesSecretReader>();
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<IAkamaiCredentialsProvider, KubernetesSecretAkamaiCredentialsProvider>();
            services.AddSingleton<IAkamaiSiteShieldClient, AkamaiSiteShieldClient>();
            services.AddSingleton<SiteShieldSyncResponseBuilder>();
        }

        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            if (env.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }
            else
            {
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            app.UseRouting();
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();
            });
        }
    }
}

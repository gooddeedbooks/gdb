using System;
using System.IO;
using Infrastructure;
using Infrastructure.AssemblyLoader;
using Infrastructure.Extensions;
using Microsoft.Extensions.DependencyInjection;
using SampleNetStandard20;
using Xunit;

namespace Module.Tests
{
    public class BasicModuleLoaderTests : IDisposable
    {
        private readonly string previousRootPath;
        private readonly string rootPath;

        public BasicModuleLoaderTests()
        {
            previousRootPath = Constants.CodeBaseRootPath;
            rootPath = Path.Combine(Path.GetTempPath(), "Module.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(rootPath, "modules", "SampleNetStandard20"));
            File.WriteAllText(
                Path.Combine(rootPath, "modules.json"),
                "[{\"name\":\"SampleNetStandard20\",\"version\":\"0.0.1\"}]");
            Constants.CodeBaseRootPath = rootPath;
        }

        [Fact]
        public void CreateContext_LoadsModuleWithSharedStartupContract()
        {
            var (context, assembly, startup) = CustomAssemblyLoadContext.CreateContext<IStartup>(
                typeof(Class1).Assembly.Location,
                "SampleNetStandard20.Class1");

            Assert.NotNull(context);
            Assert.NotNull(startup);
            Assert.Equal("Hello, World!", assembly.GetType("SampleNetStandard20.Class1")
                .GetMethod("GetString").Invoke(null, null));
        }

        [Fact]
        public void GetAssembliesToRegister_ReadsModuleManifest()
        {
            var (modules, _) = new AssemblyLoaderManager().GetAssembliesToRegister();

            Assert.Single(modules);
        }

        [Fact]
        public void AddModulesToCollection_RegistersModuleStartup()
        {
            var services = new ServiceCollection();
            services.AddModulesToCollection(rootPath);

            using (var provider = services.BuildServiceProvider())
            {
                Assert.IsType<Class1>(Assert.Single(provider.GetServices<IStartup>()));
            }
        }

        public void Dispose()
        {
            Constants.CodeBaseRootPath = previousRootPath;
            Directory.Delete(rootPath, true);
        }
    }
}

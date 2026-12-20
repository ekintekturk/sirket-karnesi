using SirketKarnesi.Integration.Tests;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Trait("Category", "Integration")]
[assembly: AssemblyFixture(typeof(DatabaseFixture))]
[assembly: Parallelization(Mode = ParallelMode.None)]

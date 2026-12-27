using Xunit;

namespace SgfDevs.IntegrationTests;

[CollectionDefinition(DisableParallelization = true)]
public sealed class CmsCollection : ICollectionFixture<CmsFixture>;

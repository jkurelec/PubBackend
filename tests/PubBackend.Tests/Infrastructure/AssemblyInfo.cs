// the tests share one database and some move the app's clock, so they run one at a time
[assembly: CollectionBehavior(DisableTestParallelization = true)]

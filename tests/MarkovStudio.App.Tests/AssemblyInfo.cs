// WinForms tests create windows and pump messages; running them on parallel threads makes them
// compete for the thread pool and the UI message queue, which can stall background simulations.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

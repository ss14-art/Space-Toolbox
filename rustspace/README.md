# Experimental server physics batching

The default path dispatches one island per claim. On a server with at least 64 islands, set `RUSTSPACE_ISLANDS=managed` or `rust` before startup to test contiguous ranges on the existing ParallelManager. Unset the variable to disable. Prediction always uses the original path. No Rust runtime or native library is required by clients.

The cost estimate adds counts of bodies, contacts and joints. The target of 24 is a heuristic. Large islands remain separate. Both planners reuse two buffers and leave the solver, per-island offsets and sequential ECS commit in place. Rust computes exclusive ends in one synchronous C ABI call per eligible solve. C# checks strict monotonicity and full coverage before dispatch. Invalid partitions, insufficient parallel work and missing or incompatible library entry points fall back to the original dispatch. Only load a trusted local build. Native memory faults cannot be recovered by this wrapper.

## Reproduce on Windows x64

From the engine root with .NET 10 and Rust 1.101.0 on PATH, in a fresh PowerShell session:

```powershell
cargo test --manifest-path rustspace/Cargo.toml --release --locked
cargo build --manifest-path rustspace/Cargo.toml --release --locked
dotnet build Robust.Shared.IntegrationTests -c Release
Copy-Item rustspace/target/release/rustspace_islands.dll bin/Shared.IntegrationTests/
$env:RUSTSPACE_TEST_NATIVE='1'
$env:RUSTSPACE_ISLANDS='rust'
dotnet test Robust.Shared.IntegrationTests -c Release --no-build --filter FullyQualifiedName~Shared.Physics
$env:RUSTSPACE_ISLANDS='off'
$env:DOTNET_TieredCompilation='0'
$env:RUSTSPACE_BENCH='1'
foreach ($limit in 4,8,12) {
    $env:RUSTSPACE_TEST_WORKERS="$limit"
    dotnet test Robust.Shared.IntegrationTests -c Release --no-build --filter FullyQualifiedName~IslandBatchTest --logger 'console;verbosity=detailed'
}
```

## Interpretation

See [physics.csv](physics.csv) for the raw window means. Windows x64, i5-12450H, 12 logical processors, .NET SDK 10.0.400, GNU Rust toolchain. Each limit is a separate process. The CVar limits helpers, the caller also participates. Actual worker utilization was not recorded. Round -1 is warmup. Six measured rounds alternate order. Each fresh scene uses 512 welded pairs, 20 warmup updates and 100 timed Physics.Update calls at a simulated 30 Hz. Zero planned batches denotes the original one-island dispatch. Each scene checks final local positions, angles and linear and angular velocities against the original scene.

The baseline uses the same binary with batching off. The measurement includes planning, FFI and physics but excludes normal game logic, networking and server startup. Differences between planners can include scheduling noise. These data do not establish an independent Rust speedup, whole-tick gains, production stability or client compatibility. Test heterogeneous islands, contacts, joint breaks, sleep, replay and full rounds before considering enablement.

The earlier [pilot](physics-pilot.csv) used the same protocol before clearing the diagnostic batch count on disabled dispatch and asserting that reset. Each benchmark scene started disabled. The pilot and final run disagree at limit 8 (Rust vs off improved by 19.0% in the pilot and regressed by 3.9% in the final run). Keep them separate. Neither run measured CPU temperature or isolated background load.

# CLAUDE.md — Transpose

Transpose is a **C# → JavaScript compiler** built entirely on **Roslyn**. It is the next
generation of the H5 project (itself a fork of Bridge.NET), rebranded and rebuilt around the
clean-room Roslyn translator. The legacy Bridge/NRefactory pipeline has been removed; Transpose is
*solely* the Roslyn-based translator and its CLI compiler.

- **Runtime global** in generated JavaScript: `Transpose` (e.g. `Transpose.assembly(...)`,
  `Transpose.define(...)`). The language-helper shim is `TransposeR`.
- **Short form** for the JavaScript runtime / config / files: `tps` (e.g. the runtime bundle
  `tps.js`, the config file `tps.json`, the JS module name `tps`, the compiler command `tps`).
- **NuGet package ids** use the `Transpose` / `Transpose.*` naming and (except for the base
  library) match each project's `AssemblyName` (e.g. `Transpose.Core`, `Transpose.Newtonsoft.Json`,
  `Transpose.Compiler`). The one exception is the base library: its `AssemblyName` is `Transpose`
  (so the DLL and runtime-detection stay `Transpose.dll` / assembly `Transpose`) but its package id
  is **`Transpose.BCL`**.

> Historical note: the codebase was renamed from H5 with a case-sensitive mapping — `H5` →
> `Transpose` (namespaces, runtime global, assembly names) and `h5` → `tps` (JS runtime file
> names, config, module name). NuGet **package ids** were subsequently renamed from `tps` /
> `tps.*` to `Transpose` / `Transpose.*` to match the assembly names (the base library's package id
> was later changed again to `Transpose.BCL`, though its assembly stays `Transpose`). Non-library tokens were
> deliberately preserved (e.g. the `<h5>` HTML tag binding in `Transpose.Core`, hash locals
> `h1..h5` in `ValueTuple`).

## Repository layout

```
Transpose.slnx                 # Solution: the compiler toolchain (.NET projects)
bootstrap.sh                   # Builds reference assemblies + transpiles the BCL/Packages with tps

Transpose/                     # The compiler toolchain
├── Transpose.Translator/      # The translator library (Roslyn -> JS).  AssemblyName Transpose.Translator
│   ├── Compilation/           #   CompilationBuilder, RoslynTranslator, TransposeAssemblies, results
│   ├── Emit/                  #   Emitter.*.cs (syntax-tree walk -> JS), JsWriter, TreeModel
│   ├── Support/               #   TransposeNaming, NameMangler, UnsupportedFeatureScanner
│   └── Runtime/tps.shim.js    #   embedded TransposeR shim (language helpers over the tps.js runtime)
├── Transpose.Compiler/        # The CLI compiler.  AssemblyName + tool command: `tps`
│   ├── Program.cs             #   arg parsing -> BuildOptions, the --timing report, watch-mode entry
│   └── WatchMode.cs           #   `tps --watch`'s dev server only: Kestrel static files + the reload socket
├── Transpose.Compiler.Core/   # Shared engine behind the CLI and Transpose.Compiler.Library — not itself
│   │                          #   packaged, like Transpose.Translator above. Namespace Transpose.Compiler.
│   ├── ProjectBuild.cs        #   one build of one project, end to end (everything `tps` does after parsing
│   │                          #   its command line): BuildOptions -> BuildOutcome, plus BuildLog
│   ├── WatchSession.cs        #   the watch engine: file watchers + debounce, the rebuild-vs-CSS-only
│   │                          #   decision, ReloadHub (websocket) and the injected live-reload script
│   ├── ProjectResolver.cs     #   reads the .csproj (raw XML), globs sources, resolves references
│   ├── ProjectXml.cs          #   csproj + <Import> flattening (shared projects' .projitems)
│   ├── PackageRestore.cs      #   `tps restore`: installs the packages ProjectResolver reads back
│   ├── NuGetSettings.cs       #   the nuget.config chain, reduced to sources + globalPackagesFolder
│   ├── NuGetVersions.cs       #   version normalization + dependency-range lower bound (shared with
│   │                          #   ProjectResolver — the two have to agree or the miss is silent)
│   ├── NuGetFrameworks.cs     #   which <group> of a nuspec's dependencies a target framework takes
│   ├── OutputBuilder.cs       #   site build (runtime + bundle + resources + index.html) + stale-output prune
│   ├── ResourceEmbedder.cs    #   embeds JS + resources into the package DLL (Mono.Cecil)
│   ├── RuntimeAssembler.cs    #   stitches Resources/*.js + generated ClassPath files into tps.js
│   ├── BuildCache.cs          #   the --incremental on-disk cache
│   ├── JsMinifier.cs          #   NUglify-based bundle minification
│   ├── CssProcessor.cs        #   strips /* … */ comments from every stylesheet (site + embedded)
│   ├── TransposeJson.cs       #   reads tps.json (output/fileName/html/resources/reflection)
│   └── MsBuildDiagnostic.cs   #   canonical MSBuild diagnostic formatting (Origin : Category Code : Text)
├── Transpose.Compiler.Library/# Compiler-as-a-library. Package id + AssemblyName Transpose.Compiler.Library
│   ├── CompilationRequest.cs  #   fluent request: in-memory sources, package/reference assemblies, settings
│   ├── CompilationResult.cs   #   JS/assembly bytes + diagnostics on success, formatted errors on failure
│   ├── ProjectBuildRequest.cs #   build a real on-disk .csproj (the library form of `tps --project`)
│   ├── ProjectBuildResult.cs  #   exit code + site directory + formatted errors/warnings + captured output
│   ├── RestoreRequest.cs      #   install a project's packages (the library form of `tps restore`)
│   ├── RestoreResult.cs       #   what was installed, plus errors/warnings/output
│   ├── TransposeWatcher.cs    #   watch mode for a host that runs its own web server: Start/BeginWatching +
│   │                          #   HandleWebSocketAsync. Used by `curiosity-cli serve --watch` (mosaik repo)
│   └── TransposeCompilerLibrary.cs # Compile/BuildProject (+Async) — serialized (CompileProgress/PhaseTimings
│                              #   and the diagnostic sink are process-wide mutable state, so concurrent
│                              #   compiles are queued, not parallel)
├── Transpose.Bench/           # Benchmark harness. AssemblyName + tool command: `tps-bench`
│   ├── MachineInfo.cs         #   CPU model / cores / RAM / SIMD-ISA detection
│   ├── CpuScore.cs            #   short deterministic CPU+memory benchmark -> normalisation score
│   ├── Scenario.cs            #   clean-slate `tps` runs (wipes bin/obj of the project closure)
│   ├── R2RCheck.cs            #   is this tps (or .nupkg) ReadyToRun-compiled?
│   ├── Report.cs              #   console / Markdown / JSON output + --baseline comparison
│   └── ab.sh                  #   interleaved A/B of two tps binaries on one project
├── Transpose.Build.Target/    # MSBuild SDK (package id Transpose.Build.Target) that invokes `tps`
├── Transpose.Template/        # `dotnet new` template (package id Transpose.Template)
├── Transpose.Translator.Tests/# MSTest suite; transpiles snippets and diffs vs native .NET on Node
│   ├── Ported/                #   the suites ported from h5, one per language/BCL area
│   └── Linq/                  #   the LINQ surface: every Enumerable/EnumerableExtras overload, every
│                              #   element type (class/struct/record/record struct/enum/nullable/tuple/
│                              #   anonymous/dynamic/…), query syntax, and the exception/edge cases
└── Transpose.WatchMode.Tests/ # MSTest suite for `tps --watch`: a real tps subprocess + headless
                               #   Chromium (Playwright). Separate project on purpose — it waits on
                               #   wall-clock events, so sharing a host with the Roslyn-heavy suite
                               #   above starved the browser and timed the waits out spuriously.

BCL/                           # The base runtime libraries
├── Transpose.BCL/             # Base library. AssemblyName Transpose, package id `Transpose.BCL`, namespace Transpose
│   ├── Transpose/             #   codegen attributes ([External],[Template],[Name],[Script],...) + markers
│   ├── System/, shared/       #   C# definitions of the .NET BCL (System.Object, string, collections, ...)
│   ├── Resources/*.js         #   hand-written JavaScript runtime primitives (Core.js, Class.js, ...)
│   └── tps.json               #   declares how Resources + generated JS combine into tps.js
└── Transpose.Core/            # Web API bindings (DOM, ES5/ES6). package id `Transpose.Core`, ns Transpose.Core

Packages/                      # Additional binding libraries (all [assembly: External])
├── Transpose.Newtonsoft.Json/ #   package Transpose.Newtonsoft.Json
├── Transpose.Newtonsoft.Json.Tests/ # MSTest suite for it: every snippet runs natively against the
│                              #   real Json.NET *and* as translated JS on Node, and the outputs are
│                              #   diffed (see its README for the documented divergences)
├── Transpose.System.Text.Json/#   package Transpose.System.Text.Json — the whole-document
│                              #   JsonSerializer/JsonSerializerOptions surface a browser app uses.
│                              #   Deliberately *not* the streaming (Utf8JsonReader/Writer), document
│                              #   (JsonDocument/JsonNode) or source-generated APIs, and no converter
│                              #   registry. Behaviour lives in Resources/Manual/JsonSerializer.js
├── Transpose.System.Text.Json.Tests/ # MSTest suite for it, with two oracles: the real
│                              #   System.Text.Json (it ships in the shared framework, so the same
│                              #   snippet binds to both), and — for the Curiosity migration —
│                              #   Transpose.Newtonsoft.Json, so every wire-format change between the
│                              #   two packages is recorded on both sides (see its README)
├── Transpose.Howler/          #   package Transpose.Howler
├── Transpose.WebGL2/          #   package Transpose.WebGL2
├── Transpose.P2/              #   package Transpose.P2
├── Transpose.HttpClient/      #   package Transpose.HttpClient
├── Transpose.HttpClient.Tests/# MSTest suite for it. The package is real C# over the browser's
│                              #   XMLHttpRequest, so the suite compiles Transpose.Core + the package
│                              #   in-process (cached on disk — Core costs ~10s), then runs each
│                              #   snippet on Node against a fake XMLHttpRequest that answers from a
│                              #   routing table and records what was sent. Everything OFF the wire
│                              #   (HttpMethod, status codes, EnsureSuccessStatusCode, options) is
│                              #   diffed against the real System.Net.Http in the shared framework;
│                              #   everything on it is pinned. See its README for the divergences: the
│                              #   simplified header model is deliberate (one value per name, a
│                              #   response's headers never populated), and the suite also records the
│                              #   eight bugs it turned up and now guards the fixes for
├── Transpose.Signals/          #   package Transpose.Signals — fine-grained reactive state (State, Computed,
│                              #   Watch, Scope, AsyncState, StateList, MapKeyed); real C#, no DOM. Packs
│                              #   the generator below into analyzers/dotnet/cs (see its README)
├── Transpose.Signals.Generators/ # the [Signal]/[Memo]/[Store] source generator (plain netstandard2.0
│                              #   Roslyn component, built by dotnet before the package)
├── Transpose.Signals.Tests/   #   MSTest suite: compiles the package in-process, runs snippets on Node,
│                              #   loads the generator as an analyzer for the generated-property tests
└── Transpose.Placeholders/    #   placeholder attributes (package Transpose.Placeholders)

benchmarks/tesserae/           # git submodule: the benchmark corpus (see Performance below)
docs/perf/                     # recorded tps-bench reports (baseline + current)
.devops/                       # Azure DevOps pipelines (one per package, plus the benchmark). The
                               #   exception is build-transpose-compiler, which publishes both
                               #   Transpose.Compiler and Transpose.Compiler.Library: they share the
                               #   unpublished Translator/Compiler.Core, so both have to ship at the
                               #   same version and are packed and pushed in one run.
                               #   Three of them carry test steps — build-transpose-compiler (the
                               #   translator + watch-mode suites), build-transpose-json and
                               #   build-transpose-httpclient — but all are commented out: the DevOps
                               #   agents are too resource-limited to run them, so the suites are run
                               #   by hand for now. Keep them that way (and keep the steps in place)
                               #   unless that changes.

docs/, logo/, lib/, External-less # docs, brand assets (see below), misc
```

### Brand assets (`logo/`)

One artwork, three derived files — regenerate all three together if it ever changes:

| File | Size | Used by |
| --- | --- | --- |
| `logo/transpose.png` | 256×256 RGBA | `PackageIcon` of **every** package (each packable csproj packs it to the package root) |
| `logo/transpose-512.png` | 512×512 RGBA | the README header image (referenced by its `raw.githubusercontent.com` URL, so it also renders on nuget.org) |
| `logo/transpose.ico` | 16/24/32/48/64/128/256 | `ApplicationIcon` of the `tps` and `tps-bench` executables (only the Windows apphost carries it; other platforms ignore it) |

The corners are transparent, so the rounded icon reads correctly on nuget.org's white
background and on a dark README. `logo/transpose.svg` is the retired pre-2026 mark, kept only so
old absolute links do not 404.

Every packable project also sets `PackageReadmeFile` and packs the repository `README.md`
(`Transpose.Placeholders` packs its own, package-specific README instead). Because that README ships
to nuget.org, links in it must be **absolute** — a relative `[x](FILE.md)` renders as a dead link
there.

## Compilation pipeline

```
sources ──► CompilationBuilder ──► CSharpCompilation + SemanticModel   (C# Latest, references = Transpose.dll [+ extras])
                                        │
                                        ├─► Roslyn diagnostics (errors) ───────────► fail
                                        ├─► UnsupportedFeatureScanner ─────────────► fail (browser-incompatible)
                                        └─► Emitter (syntax walk, semantic-guided) ► JavaScript
                                                                                     (runtime global `Transpose`,
                                                                                      helpers via `TransposeR`)
```

Entry point: `RoslynTranslator` (`Transpose.Translator`). The emitter walks Roslyn `SyntaxNode`s
guided by the `SemanticModel` and emits JS directly — there is **no** NRefactory and **no**
`SharpSixRewriter` lowering pass. See `H5.Translator.Roslyn.PORT_PLAN.md` for the original design
and the feature-by-feature roadmap (naming there predates the rebrand).

### The base reference assembly (`Transpose.dll`) and the runtime (`tps.js`)

`CompilationBuilder` always injects `Transpose.dll` as the sole BCL reference (`TransposeAssemblies`
locates it in the NuGet cache under package `Transpose.BCL` — the historical `Transpose` id is still
probed for older caches — or via the `TRANSPOSE_DLL_PATH` env var).
`Transpose.dll` redefines `System.*` with the codegen attributes that drive emission, and embeds the
JS runtime `tps.js`. Generated code runs against that runtime.

`TransposeAssemblies` also reads `tps.js` (embedded resource) for the output prelude, and computes
the set of body-less (`extern`) methods so overload numbering matches the hand-written runtime.

### The minimum compiler version (`Transpose.Build.json`)

Every assembly `tps` produces — a package DLL, a site build's DLL, and `Transpose.dll` itself — carries
a small embedded JSON stamp (`BuildStamp`, resource name `Transpose.Build.json`) recording the compiler
that built it and, as `minimumCompilerVersion`, the oldest compiler allowed to consume it:

```json
{ "compilerVersion": "26.7.1234", "minimumCompilerVersion": "26.7.1234" }
```

The minimum is simply the version that built the assembly — nothing declares it by hand. A Transpose
package's real payload is the JavaScript inside it, and how a consumer's own emitted JS binds to that
payload (names, overload numbering, the `TransposeR` helpers it calls) is decided by the *consuming*
compiler, so an older `tps` fed a newer package produces a subtly wrong bundle rather than an error.
Before compiling, `tps` therefore reads the stamp of **every** assembly the project binds against —
every reference plus the injected `Transpose.dll` — and fails with `TPS0008` if any of them needs a
newer compiler, naming the version required and the `dotnet tool install --global Transpose.Compiler`
command that installs it. The check runs before the incremental cache is consulted, so an up-to-date
build cannot skip it.

Two properties keep this out of the way of working *on* Transpose:

- **It is only enforced by a versioned Release build of the compiler.** Versions are stamped by CI
  (`/p:Version=yy.M.<buildId>`, propagated into `Transpose.Compiler.Core`, which is where
  `CompilerVersion` reads it back); a dev tree has none and pins `0.0.0` instead, which turns the check
  off. A Debug-built compiler — `bootstrap.sh`, the test suite — never enforces it either.
- **An unstamped assembly is skipped**, so packages published before this existed keep working, and
  assemblies built in a dev tree carry the `0.0.0` placeholder, which can never fail a check.

The stamp is embedded but deliberately *not* listed in `Transpose.Resources.json` — it is compiler
metadata, not a web resource, so `OutputBuilder` never extracts it into a site.

## Code-generation attributes (namespace `Transpose`)

- `[External]` — type/member is defined in external JS (no body emitted). Can be applied at the
  **assembly** level (`[assembly: External]`) — every type in binding libraries like
  `Transpose.Core` and the `Packages/*` is external this way.
- `[Name]` — override the emitted JS name.
- `[Template]` — a JS code template for a call (e.g. `[Template("Transpose.getEnumerator({this})")]`).
- `[Script]` — raw JS body.
- `[GlobalMethods]` / `[Scope]` — project static members / a type onto ambient JS globals.
- `[ObjectLiteral]` — treat a class/struct as a plain JS object.
- `[SkipTypeClustering]` / `[ConstructsTypeArguments]` / `[NeverDefer]` / `[LoadsTypeArguments]` —
  module-output chunking: keep a facade out of the reference graph, mark a generic method that
  *constructs* its type arguments reflectively, pin a type into the initial payload, and mark a
  generic method that *loads* its type arguments itself. See the module-output section.

## Building and bootstrapping

### 1. Build the toolchain (standard .NET)

```bash
dotnet build Transpose.slnx
```

This builds `Transpose.Translator`, `Transpose.Compiler.Core`, the `tps` compiler, the
`Transpose.Compiler.Library` library, the tests, and the template.

The `Transpose.Build.Target` SDK is listed in the solution so its targets are editable from the IDE,
but it is marked `<Build Project="false" />` and is **never built** as part of a solution build: it
is an MSBuild SDK package rather than code the toolchain compiles against, and building it inside
the solution fails with `NETSDK1199` (`ArtifactsPath` cannot be set in a csproj). Release it on its
own with `dotnet pack Transpose/Transpose.Build.Target`.

The BCL/Packages projects *are* in the solution, but they build only when a `tps` is on `PATH`
(their `Sdk="Transpose.Build.Target/…"` shells out to it) — the BCL is compiled by `tps`, not by
`dotnet`. Use `./bootstrap.sh` for a dev tree.

### 2. Bootstrap the BCL/Packages

```bash
./bootstrap.sh
```

The base library is special: it *defines* the C# BCL, so it is compiled to a **self-contained
reference assembly** `Transpose.dll` (`NoStdLib`, no framework references) rather than transpiled.
Every other project is a JavaScript binding library that `tps` transpiles, binding against the base.
`bootstrap.sh`:

1. builds `Transpose.dll` (base) and `Transpose.Core.dll` (core) reference assemblies,
2. runs `tps` on `Transpose.Core` and each `Packages/*` library, emitting their JS into
   `artifacts/bootstrap/`.

Step 1 is the **third** reader of these sources (after `tps` and the IDE): `build_ref` synthesizes a
plain `Microsoft.NET.Sdk` project and hands them to real csc, which never sees the `LangVersion` the
Transpose SDK injects. So it *reads* that version out of `Sdk.targets` rather than writing a number of
its own — hard-coding one is exactly what let the two drift, and it did: `Transpose.Core` built fine as
a reference assembly at 7.2 while `tps` rejected the same file at 14 over `class required`, a C# 11
keyword. **No Transpose project pins `<LangVersion>`**; the SDK's injected value is the only one.

Transpose.Core and all seven `Packages/*` libraries currently transpile successfully.

Which path `tps` takes for a project is decided by its **assembly name**, not by its resolved
references: `outputBy: ClassPath` selects the runtime build only for the base library (assembly name
`Transpose`). A binding library may declare `ClassPath` for its own JS layout — `Transpose.Newtonsoft.Json`
does — and must still take the package path, because it *binds against* the BCL rather than defining it.
Keying that off a resolved reference to `Transpose.dll` does not work: the translator **injects** the base
library instead of taking it from the project's references, so in a dev tree (where the
`Transpose.BCL` PackageReference is not in the NuGet cache) such a project resolves zero references and
looked like the base library — which compiled it self-contained and failed with `CS0518` on every
predefined type.

### 3. How a normal project builds

A user project references the `Transpose.Build.Target` SDK, which runs `tps` once per project:

```
tps --project <proj.csproj> --configuration <cfg> --assembly-version <v>
```

The SDK passes `--incremental` by default; a project turns it off with
`<TransposeIncremental>false</TransposeIncremental>`.

The SDK also sets `TRANSPOSE_NO_BUILD_REFERENCES=1` (the `--no-build-references` flag, as an environment
variable so an older `tps` ignores it rather than rejecting it): MSBuild has already built every
`ProjectReference` with its own `tps` run, so `tps` binds against their DLLs as they are on disk instead
of building them again. It used to rebuild them, and several dependents of one library (Tesserae's three
themes) wrote its DLL from several processes at once (`TPS0004`, file in use). A bare `tps --project`
still builds the whole reference chain itself, one project after another.

`tps` reads the csproj directly (no MSBuild evaluation), globs `**/*.cs`, resolves
`PackageReference`s from the NuGet cache (which it can now fill itself — see **Restoring packages**
below), synthesizes `[assembly: ...]` from `<AssemblyAttribute>` items, transpiles, and writes the
site (runtime + bundle + resources + `index.html`) or a package DLL (`--emit-package`). **There is no compilation server** — the new compiler is a plain CLI, by
design. There *is* an opt-in build cache (`--incremental`, off by default) — see
**`TODO.incremental.md`** for what it reuses, why that is sound, and what it measures; a build with
the cache disabled behaves exactly as it always did.

#### Source generators run the way MSBuild picks them

`tps` runs Roslyn source generators (`SourceGenerators`, `Transpose.Translator/Compilation`) over the
project right after `CompilationBuilder` builds the compilation, and translates the result. Which
generators run is decided the way MSBuild decides it, by `ProjectResolver` (`ResolvedProject.AnalyzerPaths`):

- **A referenced package's `analyzers/` folder**: `analyzers/dotnet/cs` plus the neutral
  `analyzers/dotnet`, or the highest `analyzers/dotnet/roslynX.Y/cs` not newer than the Roslyn `tps`
  carries. Only the winning version of a package is read, transitive packages included, and
  `ExcludeAssets`/`IncludeAssets` that drop `analyzers` are honoured.
- **An `<Analyzer Include="…"/>` item**, and a **`ProjectReference` with `OutputItemType="Analyzer"`**:
  its output DLL is loaded, and the project is neither compiled by `tps` nor referenced.

Each generator DLL is loaded from bytes into a collectible context (so a rebuilt generator is picked up
by a long-running host, and the file is not locked), cached by path, length and write time. Generators
see global options: `build_property.RootNamespace`, `AssemblyName`, `ProjectDir`, `TargetFramework`,
`Configuration` and `build_property.TransposeCompiler = tps`. A generator that throws fails the build
with `TPS0011` naming it; an analyzer DLL that does not load is the warning `TPS0109`. Only generators
run: analyzers' diagnostics are an IDE matter. A project with generators gives up the body-only
incremental path (a generator can read any body), and the settings fingerprint hashes each analyzer
DLL, so a changed generator rebuilds. `Transpose.Compiler.Library`'s `CompilationRequest` takes no
analyzers yet. Covered by `SourceGeneratorTests`.

#### The compiler and the IDE must read the same csproj

Nothing compiles a Transpose project except `tps` — the SDK drops `CoreCompile` — but an IDE still
evaluates the project with MSBuild and analyses the sources with its own compiler front end (Rider's
ReSharper engine, VS's Roslyn). Wherever the two disagree about a property, the editor reports errors
on code that builds, or accepts code that does not. Two things keep them in step:

- **`LangVersion` is *overwritten* in `Sdk.targets` with the one version the compiler supports (C# 14
  today), and `tps` ignores the project's own value.** There is only one such version — whatever the
  Roslyn `Transpose.Translator` references understands — so it is not a project's to choose: a lower
  pin can only reject syntax that translates fine, and `latest` is a different statement altogether
  ("whatever the *reader's* Roslyn supports"), which puts an editor or SDK newer than the compiler on
  a language `tps` cannot parse. Writing the number in both halves is what keeps them reading the same
  C#; `ProjectPropertyPrecedenceTests.LangVersionMatchesTheCompiler` fails if a Roslyn bump raises the
  newest version and `Sdk.targets` is not updated with it. It has to be written in `Sdk.targets`, after
  the project body and after Roslyn's `Microsoft.CSharp.Core.targets` — which caps an *unset*
  `LangVersion` at the newest version the *target framework* supports (7.3 for netstandard2.0, which
  every Transpose project targets), so a default written anywhere earlier is either capped away or
  beaten by a project's pin. `bootstrap.sh` is the one place that compiles these sources *without* the
  injection (plain csc, for the reference assemblies), so it reads the number back out of `Sdk.targets`
  instead of repeating it. That cap is about the framework a compilation binds against; a Transpose
  project binds against `Transpose.dll` and is never handed to csc, so it does not apply, and leaving
  it in force had every project analysed as C# 7.3 while `tps` compiled at the latest — modern C# (a
  switch expression, a target-typed `new`, a collection expression) showing up in the editor as an
  error in code that built cleanly.
- **`TRANSPOSE` is appended to `DefineConstants` in `Sdk.targets`** (after the project body, so a
  project that assigns `DefineConstants` outright cannot drop it). `tps` defines it unconditionally;
  without it in the evaluated project an editor analyses the `#if !TRANSPOSE` half of shared source —
  the half written against the real BCL — and reports errors in code this project never compiles.

The corresponding rule on the compiler's side is that `ProjectXml.Property` answers with the **last**
declaration of a property, as MSBuild's last-write-wins evaluation does, skipping declarations guarded
by a `Condition` while an unguarded one exists (conditions are evaluated nowhere in this resolver, so a
guarded value cannot be trusted). Reading the *first* is what let Curiosity.FrontEnd.API — which pins
`<LangVersion>` twice, 7.2 then 7 — compile at 7.2 while Rider analysed it at 7 and flagged eighteen
errors nothing was failing on. `ProjectPropertyPrecedenceTests` pins the rule.

Because there is no MSBuild evaluation, `ProjectXml` does the one bit of evaluation that changes
which files compile: it follows `<Import Project="…"/>` transitively and flattens the result, so a
**shared project**'s `.projitems` (where its `<Compile>` items live) is picked up. Each item is
expanded against the directory of the file that *declared* it for `$(MSBuildThisFileDirectory)`, and
against the project directory for a plain relative path — MSBuild's two rules. Any other `$(…)`
property is not guessed at: such an import or item is skipped, which is why SDK-internal imports
(`$(MSBuildToolsPath)…`) never get followed. Conditions are not evaluated anywhere in the resolver.

### `tps` CLI options (selected)

`--out/-o`, `--site-dir`, `--configuration/-c`, `--emit-package`, `--separate-assemblies`,
`--with-runtime`, `--reference/-r <dll>` (extra assemblies not in the NuGet cache),
`--define/-D <SYM>`, `--assembly-version <v>`, `--project/-p`, `--quiet/-q`,
`--incremental` / `--no-incremental` / `--cache-dir <dir>` (reuse the previous build; off by default),
`--timing` (per-phase time + allocations), `--timing-json <file>`,
`--type-sizes [n]` / `--type-sizes-json <file>` (how many bytes of JavaScript each type emitted, largest
first; also `TRANSPOSE_TYPE_SIZES=1`/`=20` and `TRANSPOSE_TYPE_SIZES_JSON=<file>`, which reach an
MSBuild-driven build),
`--metadata-only-assembly` / `--no-metadata-only-assembly`,
`--max-errors <n>` (a cap; by default **every** error is reported, ordered by file and line),
`--no-build-references` (bind against referenced projects' DLLs as they are, instead of building them;
the SDK sets it), `--restore` (install the project's packages before building; `--source`/`--packages` go with it — see
**Restoring packages** below),
`--watch` / `--watch-port <n>` (rebuild a site on every source change — root project and every
referenced project — and serve it over Kestrel on localhost; the served index.html carries an
injected script that reconnects over a websocket and reloads the page after each rebuild, or swaps
the page's stylesheets in place when only CSS changed; see `Transpose.Compiler.Core/WatchSession.cs`
for the engine and `Transpose.Compiler/WatchMode.cs` for the dev server).

### Restoring packages (`tps restore`)

`tps` resolves a `PackageReference` by reading the package's folder out of the NuGet global-packages
cache, and filling that cache was `dotnet restore`'s job — so compiling with a tool that otherwise
needs nothing but itself required the whole .NET SDK, for one command. A container that ships `tps`
(or hosts `Transpose.Compiler.Library`) had to ship the SDK with it. `PackageRestore`
(`Transpose.Compiler.Core`) does it instead: `tps restore <project>`, `tps <project> --restore`, or
`TransposeCompilerLibrary.RestoreAsync(new RestoreRequest(csproj))`.

**It is not a general-purpose NuGet client, and the shape of what it is follows from one rule: it has
to install exactly what `ProjectResolver` goes looking for afterwards.** The two are halves of one
operation, and a disagreement between them is *silent* — the package is on disk, the resolver looks
for it under a name nothing wrote, and the build reports missing types for a package that restored
perfectly. So:

- **The graph walk mirrors the resolver's**, per project in the ProjectReference closure rather than
  over one union of their declared sets. Both rules matter and they interact: a package a project
  declares itself suppresses every transitive demand for it *within that project*, but a sibling
  project that does not declare it still resolves the transitive version, and the build binds the
  higher of the two — a union-based restore would leave that second version uninstalled.
- **Version normalization and range reading live in `NuGetVersions`**, used by both sides. NuGet
  installs `1.0` as `1.0.0`, and the resolver now tries both spellings.
- **Every version the walk reaches is installed**, including several of one package reached through
  different dependencies. They look redundant and are not: the resolver walks each one and follows its
  nuspec, so a version left uninstalled is a dependency chain that stops being followed.
- **A package is laid out the way NuGet lays it out** — lower-cased folder and nuspec, the `lib` tree,
  the `.nupkg` and its `.sha512`, `.nupkg.metadata` written last — extracted to a staging folder and
  moved into place, so a folder that exists is a folder that is complete. Measured against a
  `dotnet restore` of the starter front-end: the same thirteen packages at the same versions, laid out
  the same way, byte-identical `.nupkg` and `.sha512`. The one value that differs is the marker's
  `contentHash` (NuGet's is the *signed content* hash, past the signature; ours is the file's), which
  is read back only to validate a `packages.lock.json` — a file nothing in this toolchain writes.

Sources are a folder of `.nupkg` files or a V3 feed's `index.json`, read from the `nuget.config` chain
(`NuGetSettings`) with `--source` consulted **first** — a host that ships the packages it was built
from should answer out of that folder rather than reach a feed for a version it already has. A config
that clears or disables every source is respected rather than answered with nuget.org; the default
source is only assumed when no config said anything about sources at all.

**A package the project declares and no source has is an error (`TPS0009`); one reached through a
dependency is a warning (`TPS0108`).** The dependency group this walk picks is the one NuGet would
pick (`NuGetFrameworks`), but there is no lock file to check that against, and a transitive package
that is genuinely needed and absent surfaces afterwards as a C# error naming the type — which says
more than a restore can.

Deliberately out of scope, because nothing in the toolchain reads them: lock files, package-source
mapping, authenticated feeds, signature verification, `project.assets.json`, and **floating versions**
(refused outright — the resolver looks a package up by the exact version the project writes down, so
installing *some* version would leave the build unable to find it). Also out of scope: the project's
**SDK package** (`Sdk="Transpose.Build.Target/…"`). `tps` never reads it; building the same project
*through MSBuild* still needs it, and only MSBuild resolves it.

Covered by `PackageRestoreTests`, which builds real `.nupkg` files into a temp folder source, so the
whole restore path is exercised with no feed to reach.

### Diagnostics are in MSBuild's canonical format

Every error and warning `tps` prints goes through `MsBuildDiagnostic` (`Transpose.Compiler`), which
writes the [canonical MSBuild/Visual Studio
form](https://learn.microsoft.com/visualstudio/msbuild/msbuild-diagnostic-format-for-tasks)
`Origin : Subcategory Category Code : Text`:

```
/src/App/Main.cs(17,20): error CS0103: The name 'x' does not exist in the current context
tps : error TPS0002: No .csproj found at '/src/Nope'.
```

MSBuild scans a tool's stdout **and** stderr line by line and promotes matching lines to real build
errors/warnings, so this is what makes a `tps` compile error land in the IDE's error list, navigable
to the file and line, instead of scrolling past as console text. Three rules follow from that:

- The **`error`/`warning` category is mandatory** and the file must be an **absolute** path — a
  relative one is resolved against the caller's working directory. Diagnostics with no source
  location are attributed to the tool (`tps`), with a `TPS####` code (errors `TPS0001`–`TPS0099`,
  warnings from `TPS0100`; the codes are a shipped contract, so retire rather than reuse one).
- The text must be **one line**; MSBuild matches per line, so a multi-line message would be
  truncated. A crash reports its exception chain on the diagnostic line and the stack frames
  separately.
- Everything else `tps` prints — progress, `--timing` tables, the "N error(s)" summary — must **not**
  match, or a build grows errors nobody wrote. `MsBuildDiagnosticFormatTests` guards both directions
  against MSBuild's own regex.

#### Why `dotnet build` looks silent (and why that is not fixable here)

Since .NET 9, `dotnet build` defaults to MSBuild's **terminal logger** whenever stdout is a terminal.
It renders *only* errors, warnings and a per-project summary: every `Message` and every line an
`Exec`ed tool writes is dropped at default verbosity **and** at `-v:normal`, whatever its importance
and regardless of `ConsoleToMsBuild`. Only `-v:detailed`/`-v:diagnostic` or `-tl:false` bring them
back — measured across all four channels (`Message` high/normal, `Exec` stdout, `Exec` stderr).

So the canonical diagnostic form above is exactly what makes a `tps` error visible; the progress
lines, the `OK — built …` summary and the timing table cannot be surfaced from a targets file at all.
This is **not** a regression against h5: an h5 project built with the real `h5` toolchain shows all of
its `[info] …` lines under `-tl:false` and **none** under `-tl:true`, identically — the two SDKs'
`Exec` invocations are the same shape. If you remember h5 printing them, that was the classic logger
(pre-.NET 9, a pipe, or CI).

What the SDK does about it: `_TransposeBuild` writes the compiler's full captured output to
`obj/<Configuration>/<tfm>/tps.log` on every build, and the failure error (`TPS1002`) points there.
For an interactive build that should show its work, use `dotnet build -tl:false`.

## Performance

A clean build's cost, and how to measure it, is documented in **`TODO.optimization.md`** (the running
log of what has been tried, including what did not work) and the **`transpose-performance`** skill.
The short version:

- `tps --timing` prints a per-phase breakdown with the bytes allocated in each phase, plus GC and
  peak-working-set totals. `--timing-json` writes the same machine-readably.
- `tps-bench` (`Transpose/Transpose.Bench`) reports the machine (CPU/cores/RAM/ISAs), scores it with a
  short deterministic CPU+memory benchmark, then times clean-slate builds and normalises every timing
  by that score so results from different machines are comparable. `ab.sh` interleaves two compilers.
- The compiler's runtime configuration is load-bearing: `<TieredPGO>false</TieredPGO>` and Server GC
  in `Transpose.Compiler.csproj` (plus `runtimeconfig.template.json`) are together worth ~40% of a
  build. Do not "tidy them away".
- Any change here must keep the emitted site **byte-identical** — output is reproducible, so
  `diff -r` against a baseline compiler is the gate. The emitted **assembly** is reproducible as well
  (`deterministic: true`), so the DLL is diffable too. The test suite is the other gate. One line of a
  bundle is deliberately *not* reproducible — the per-build `Transpose.Require.cacheBust("…")` stamp
  (see the Require section) — so export `TRANSPOSE_CACHE_BUST=fixed` for both builds before diffing.
- The benchmark corpus is the **tesserae** submodule at `benchmarks/tesserae`
  (`git submodule update --init benchmarks/tesserae`). Recorded reports live in `docs/perf/`.
- **Debug and Release are structurally different builds.** Debug emits a *metadata-only* assembly
  (full metadata, `throw null` bodies — ~18% faster, and sound because a Transpose assembly binds
  against the stand-in BCL and can never execute); Release emits full IL. Consequently the SDK
  **refuses to package a Debug build**: `GeneratePackageOnBuild` is forced off and `dotnet pack -c Debug`
  fails with TPS1001. Pack Release.
- **The published tool is ReadyToRun.** `TransposePackRidSpecificTools=true` makes one `dotnet pack`
  produce a ReadyToRun `Transpose.Compiler.<rid>` package per RID plus the outer selector package;
  `dotnet tool install Transpose.Compiler` resolves the right one. That is worth ~1 s off *every*
  invocation, and `.devops/build-transpose-compiler.yml` gates on `tps-bench --verify-r2r` so it cannot
  be lost silently. Benchmark an R2R publish, not a `dotnet build` output, or you understate the
  shipped compiler.

## Known remaining work (compilation-related)

- **Runtime assembly build (done).** `tps --build-runtime` (auto-selected when a project's `tps.json`
  declares `outputBy: ClassPath`) transpiles `Transpose.BCL` into `Resources/.generated/*.js`,
  stitches those with the hand-written `Resources/*.js` primitives per `BCL/Transpose.BCL/tps.json`
  into `tps.js` + `tps.meta.js`, and emits `Transpose.dll` with those bundles embedded as manifest
  resources **through Roslyn's emitter** (the bundles are passed to `Compilation.Emit`, never via a
  Mono.Cecil post-process — Cecil's writer injects an `mscorlib` assembly reference that would stop
  Roslyn from treating the runtime as the corlib downstream, i.e. `CS0518: predefined type … not
  defined`). The result is a clean core library (zero assembly references) that doubles as the sole
  BCL reference. `dotnet build`/`pack` wraps it into the **`Transpose.BCL`** NuGet package
  (`lib/netstandard2.0/Transpose.dll`), and the translator tests run end-to-end against it.
- **`outputBy` file-layout modes** (Class/ClassPath/Namespace/…): `ClassPath` (used by the runtime
  build above) is implemented; the other layouts still emit a single bundle.
- **The output shape follows the build, not tps.json (`JsOutputProfile`).** There is no
  `outputFormatting` setting; it was removed because it let a project decide something that is not its
  to decide. A **Debug** site is one formatted bundle and is *never* chunked, whatever `outputBy` says
  — stepping through one readable file is what a Debug build is for, and a stack trace spread over
  sixty on-demand chunks is not. A **Release** site is one minified bundle, or the chunked module
  output when `outputBy: "Module"` asks for it. A **package** (`--emit-package`, i.e. any library)
  ships **all three** — the formatted bundle, the pre-minified bundle, and the module entry with its
  chunks — because it cannot know how it will be consumed; each is tagged with a `JsVariant` in
  `Transpose.Resources.json`, and a referencing site build keeps exactly the set its own profile calls
  for. That is what lets one published Tesserae be debugged as a single readable bundle by one
  application and fetched in pieces by another, with no rebuild in between.

  Two consequences worth knowing. The three variants need distinct names *inside* the DLL and the same
  name *in the site* (application code fetches the bundle by name), so the module entry travels as
  `<Assembly>.mjs` and the manifest's `SiteName` renames it to `<Assembly>.js` on the way out. And a
  library no longer declares its own compiled output in `resources` to force both variants into the
  package — that was a Bridge-era workaround for a consumer that could not choose, and such a group now
  contributes only its load flag; `"loadCompiledOutput": false` is the direct way to say "copy my
  bundle but do not script it" (Curiosity's Admin package, which the app fetches itself).

  **`dontLoadReferences` is the same decision made by the consumer.** `loadCompiledOutput` lets a
  *library* say "copy my bundle but do not script it"; a list of assembly names in the *application's*
  tps.json says the same about a library that did not — the case a published package cannot decide for
  itself, because only one of its consumers wants it lazily. Each entry is matched case-insensitively
  (with `*`/`?` wildcards, and a `.dll` suffix tolerated) against a referenced assembly's name;
  everything that assembly contributes is still extracted into the site — its bundle, its authored
  scripts, its stylesheets — and none of it is referenced from index.html, the same reach the resource
  `load` flag has. Loading it is then the application's job (`Transpose.Require`, `Transpose.Modules`),
  and reaching the deferred code before that fails at run time exactly as it would for any library the
  page never loaded. An entry matching no reference is a warning (`TPS0106`), because its failure mode
  is otherwise silent: the library goes on loading as if the setting were not there. Measured on an app
  referencing `Tesserae.Plotly`: 10.5 MB (`Tesserae.Plotly.js` + `plotly.js`) off the initial payload,
  with the chart screen fetching both — through `Require`'s `.js`/`.min.js` fallback, which is what
  makes one spelling work in a Debug and a Release site alike — the first time it opens.

  Minification is NUglify-based (`JsMinifier`), pinned to `NUglify 1.21.15`; the legacy compiler used
  1.20.7, but that version mis-parenthesised a `??` operand of `&&`/`||` and emitted invalid JS, fixed
  in NUglify 1.21.14 — not the newer 1.22.0, which regressed by inserting a stray empty statement when
  unwrapping a braced if/else body. A package's JavaScript is never re-minified by its consumer: the
  pre-minified variant it ships is simply extracted (the runtime's `tps.min.js` / `tps.meta.min.js` come
  from `tps --build-runtime`, a library's from `CollectEmbeddableItems`). **A module entry and its chunks
  are always minified, and keep their own names while being so** — there is no `.min.mjs`, because only a
  chunked Release site ever loads one (a Debug build is a single readable bundle, and a Debug consumer of
  a package takes that bundle rather than its chunks), so the readable form is never the form served and
  there is nothing for the formatted/minified switch to choose between. NUglify parses ES module syntax
  and preserves the specifiers verbatim, which is all that is required, since the runtime fetches a chunk
  by the path written in its import; minification is nonetheless wrapped so a parser error falls back to
  the readable text rather than failing a build (`OutputBuilder.MinifyModule`, `JsMinifierTests`).
  `OutputBuilder` writes exactly one `index.html`, linking the variant this build produced.
  **Source maps** for the emitted bundle are still remaining.

  **The `.js` ⇄ `.min.js` switch only applies to a file that exists in both variants.** For a compiled
  bundle that is now decided by the variant tag; for *authored* JavaScript it is still decided by the
  name, which is how a library declares a vendored bundle it wants both variants of (Tesserae's
  `tss-dep.js` + `tss-dep.min.js`, Curiosity's `ExternalBundle` pair) — and the same rule applies
  whether the site build reads the pair from disk or extracts it from a package, so neither path
  **scripts** both halves. A resource that ships in **one** variant — Monaco's `editor.main.js`, a
  vendored `d3.min.js` — has no other variant to switch to and is copied through under its authored
  name in *every* configuration. Renaming it would break the app: a module loader, a `new Worker(...)`
  or an import map fetches that file by a path the compiler does not rewrite
  (`PackageResourceVariantTests`).

  What the switch decides is which half index.html **links**, not which halves exist. The minified
  name of a declared pair is **written in every configuration**, because code that fetches a bundle on
  demand asks for it by name (GraphKit's `assets/js/graph-kit.min.js`, Monaco's loader) and cannot
  know which configuration built the site around it — a Debug site that carried only the formatted
  half answered those fetches with a 404. The formatted half stays Debug-only: nothing fetches the
  readable copy of a bundle a Release site already minified. And when a pair is declared but its
  minified half **matches no file** — a bundler that was never run, only the readable artifact checked
  in — the formatted file is copied under the minified name, both into a site and into a package.
  Before that, the `.js` group stepped aside for a sibling that produced nothing and a Release build
  emitted *neither* half.

  Two NUglify transforms are switched off through `CodeSettings.KillSwitch` because they are unsound
  for the JavaScript we emit, and `JsMinifierTests` guards both. Besides the `??`-under-`&&` collapse
  above, **`InvertIfReturn`/`InvertIfContinue`** rewrite a guard clause by moving every following
  statement into a *new* block (`if (c) return; rest…` → `if (!c) { rest… }`). That is fine for `var`
  and wrong for `let`: we emit locals as `let` (`LocalDeclKeyword`) and hoist a C# local function to
  the top of its block as a `var f = () => …` (it must be callable before its textual position), so
  the closure ends up *before* the guard and the `let` it captures ends up *after* it — the
  declaration is swept into the new block and the closure throws
  `ReferenceError: <name> is not defined`. Disabling both costs ~0.03% of bundle size.

  The lesson is more general than the two flags: **a minification bug is invisible to the test
  suite**, which runs the *formatted* output on Node — that output was valid JavaScript in both
  cases. Only `JsMinifierTests` exercises the minified form, so a bug reported against a
  `*.min.js` belongs there.
- **Value-copy semantics are scoped to in-source structs.** A struct copy (assignment, by-value
  argument/return, array fill, boxing, a collection insert, `with`) clones the value — including,
  since `StructAndClassInitializerTests`, its struct-typed slots recursively — but only for a struct
  **declared in the compilation being translated** (`IsSourceStruct` in `Emitter.Expressions.cs`).
  A struct from a referenced library, a BCL struct and a **ValueTuple** are copied by reference, so
  `var b = a; b.Inner.V = 9;` still writes through `a` for those. Widening it would make every
  `DateTime`/tuple assignment allocate, so it is a deliberate trade-off rather than an oversight.
- **A span is a real window onto an array (`Emitter.Spans.cs`).** `Span<T>`/`ReadOnlySpan<T>` are
  transpiled C# structs (`BCL/Transpose.BCL/System/Span.cs`) over `_array`/`_offset`/`_length`, and every
  place C# makes one goes through `TransposeR.toSpan(value, SpanType)` → the static `$fromArray`. C# 14's
  first-class span conversions (array → span, span → read-only span, string → `ReadOnlySpan<char>`) are
  language conversions, not `op_Implicit` calls, so before this nothing built the span at all and
  `s[0] = 1` on a bare array threw "setItem is not a function". Covered: those conversions (including an
  extension receiver, `EmitExtensionReceiver`), a collection expression or `params` argument into a span,
  `stackalloc` into a span (a pointer target is still rejected), `"text"u8` (encoded at compile time),
  `span[a..b]` (`TransposeR.spanRange`), `foreach (ref var x in span)` (the enumerators' `$ref$Current`),
  `ref span[i]` (`getItem$ref`), and a string constant pattern or `switch` over `ReadOnlySpan<char>`
  (`TransposeR.spanEqualsString`). The fixed-name members (`$fromArray`, `length`, `setItem`,
  `getItem$ref`, `$ref$Current`) are the contract the runtime helpers and the emitter share. Roslyn only
  accepts the `Span<T>` → `ReadOnlySpan<T>` conversion operator when it is declared **on `Span<T>`**.
  `MemoryExtensions` deliberately has no `Reverse`/`Sort`: C# 14 would rebind every existing
  `array.Reverse()` LINQ call to an in-place `void` span method. `SpanTests`.
- **Implicit `Index` support is rewritten at the argument (`TryEmitImplicitIndexArgument`).** A type with
  an `int` indexer and an `int` `Length`/`Count` accepts `x[^n]`; the argument becomes `len - n` (or
  `idx.GetOffset(len)`), so every indexer shape and every use (read, write, compound, `++`) is covered at
  once. A receiver with side effects is rejected, since it is read twice.
- **A `ref` local or `ref` return is a cell (`Emitter.RefCells.cs`).** JavaScript has no by-reference
  alias, and `ref expr` used to collapse to the value of `expr` — a ref local held a copy and every write
  through it was lost, silently. A reference is now an object whose `v` reads and writes the location
  (`TransposeR.ref`/`refElem`), the shape a `ref`/`out` parameter's holder already had, so one passes for
  the other. The representation is decided **per member**, because a consumer compiled later must agree
  with the assembly that emitted it: a ref-returning method, local function or delegate returns the cell
  and its call is dereferenced except in a ref context; a ref-returning property or indexer keeps its
  ordinary accessor shape (`P`, `getItem`/`setItem`) as a value view over a cell accessor
  (`$ref$P`, `getItem$ref`), so every existing read/write path is untouched; and members of the runtime
  packages (`Transpose`, `Transpose.*`) keep value semantics, because `Span<T>`'s indexer is a
  ref-returning indexer the runtime and every published consumer read as a value. A call with `ref`
  arguments to a ref-returning callee passes live cells rather than write-back holders, since the
  callee may return one of them (`Pick(ref a, ref b) = 99`). `RefLocalAndReturnTests`.
- **A caught JavaScript error is mapped onto its .NET exception.** Every emitted `catch` starts with
  `let $e = System.Exception.create($ex)` — `TypeError` → `NullReferenceException`, `RangeError` →
  `ArgumentOutOfRangeException`, any other `Error` → `SystemException`, anything else → `Exception` — and
  a real `System.Exception` passes through unchanged. Before it, no typed clause could match a null
  dereference, which is a `TypeError`. The clauses and catch variables see `$e`; `$ex` stays the thrown
  value, so an unmatched clause and a bare `throw;` rethrow the **original** error (a JavaScript caller
  or the browser console still sees the `TypeError`), and `create` caches the wrapper on the error
  (`$tpsException`) so every C# catch it passes through gets the same object. One consequence:
  `Script.InstanceOf(e, TypeError)` on a catch variable is false — `e` is the wrapper; its original is
  `errorStack`. `JavaScriptErrorCatchTests`.
- **An `async void` body reports its fault (`TransposeR.fireAndForget`).** Every other async body
  returns a tps.js Task through `TransposeR.fromPromise`, but an `async void` method, an `async void`
  local function, and an async lambda converted to a **void-returning delegate**
  (`window.setTimeout(async _ => …)`, a DOM event handler) produce a Task nobody can reach — the
  delegate's caller has no return value to await. Handing one back lost the failure *in silence*, and
  more completely than plain JavaScript would: `fromPromise` attaches a rejection handler, so the
  engine's unhandled-rejection report never fired either, and nothing in the runtime reports an
  unobserved faulted Task. Those bodies therefore emit through `TransposeR.fireAndForget`, which
  returns nothing and reports the fault — `console.error` by default, or the handler an application
  installs with `Transpose.Script.SetUnhandledExceptionHandler`. That is the browser's analogue of
  .NET rethrowing an async void fault on the SynchronizationContext, and like .NET it reports *every*
  exception, cancellation included. Deciding it by the **converted delegate's** return type is what
  keeps it narrow: a lambda with a natural function type (`var f = async () => …`) and
  `Task.Run(async () => …)` both infer a Task-returning delegate, so their Task is still returned.
  See `EmitMaybeAsyncBody` (`Emitter.Members.cs`), `ConvertsToVoidDelegate`
  (`Emitter.Expressions2.cs`) and `AsyncVoidFaultTests`.
- **An instance method group is converted through the delegate cache
  (`Transpose.fn.cacheBindMember`).** `Function.prototype.bind` mints a fresh function on every call,
  so emitting `(recv).M.bind(recv)` gave each conversion of one method group its own identity. The
  shape that reports it is an event handler: `el.RemoveEventListener("click", OnClick)` hands the DOM
  a different function than `el.AddEventListener("click", OnClick)` did, so the handler is never
  removed and stays attached for the life of the page. The same cause made
  `Action a = OnClick, b = OnClick; a == b` answer **false** where .NET answers true — a bound
  function carries none of the target/method identity `Delegate.Equals` compares — and the receiver
  was written into the emitted expression **twice**, so `Get().OnClick` called `Get()` twice and bound
  the second object to a method read off the first, where C# evaluates a method group's receiver once.

  All three are one fix, and the mechanism was already in the runtime: `fn.cacheBind` (inherited from
  h5, defined and never called) returns the same delegate for a (target, method) pair, hanging the
  cache off the target as `$$bind`. `cacheBindMember` is the same thing taking the method **name**
  instead of the method, which is what lets the emitter write the receiver once. Two corrections came
  with putting it to use: the cache is now keyed by the **bound arguments** as well as the method, or
  a generic method group threaded with different type arguments (`Show<int>` vs `Show<string>` — they
  are one `$method`) would hand the second one the first one's binding; and `$$bind` is defined
  **non-enumerable**, because the target can be a plain JS object or an `[ObjectLiteral]` whose whole
  purpose is to be read by hand-written JavaScript, and an own enumerable array would show up in
  `Object.keys`/`for-in` and make `structuredClone` refuse it.

  A **static** method group is untouched: it is already a stable reference, and it binds only to thread
  type arguments. A **lambda** is untouched too — each one is its own delegate, exactly as in .NET, so
  removing a handler written as a lambda still means keeping the reference. Covered by
  `DelegateIdentityTests`.
- **A JavaScript array is adopted by the first `is`/`as` that proves its element type
  (`System.Array.matchesUntyped`/`adopt`).** An array off the wire — `JSON.parse`'d, handed over by a
  binding, built by hand-written JS — is a real JS Array the runtime's helpers duck-type over happily
  (indexing, `Length`, `foreach`, LINQ, `CopyTo`, `Sort` all work), but it carries no `$type`, and
  that used to end the conversation: `System.Array.is` dropped the requested element type and answered
  "it is an array", so a `[1,2,3]` matched `string[]`, `bool[]` and `DateTime[]` alike. The first arm
  of an `is int[]` / `is string[]` chain therefore always won and the variable it bound failed on its
  first real use, a page away from the test. The element type is recorded nowhere but it *is*
  observable, so it is read off the elements — each one through the same `Transpose.is` a scalar
  would use, so the rules are the existing ones rather than a second set.

  Having proved it, the test **adopts** the array: `$type` is recorded and from there on it *is* a
  C# `T[]`, which is the other half of the same report — `GetType()` said `Array` (not even a C# type
  name), `GetElementType()` was null and `ToString()` said `System.Array`. Adoption keeps the array's
  **identity** (it is not copied, so writes still cross both ways), and the stamp is **non-enumerable**,
  which is the whole difference between adopting a foreign array and creating one: `System.Array.type`
  assigns `$type` plainly, and an own *enumerable* function property makes `structuredClone` refuse the
  array outright — so merely **testing** a value would have broken a later `postMessage` of it. It is
  also best-effort: a frozen array keeps the weaker identity rather than failing a test that is true.

  Two edges are deliberate. An **empty** array matches any `T[]` and is *not* adopted — there was no
  element to read a type off, so pinning it would be a guess that made the next question about the same
  array answer false. And because every JS number is a double, a fresh `[1,2,3]` answers true to both
  `int[]` and `double[]`: **whichever asks first settles it**, and the other then answers false exactly
  as it would for an array Transpose built. That is the cost of having a type identity at all, confined
  to the numeric types JavaScript cannot tell apart, and it is the ambiguity the next bullet already
  carries. A real C# array never reaches any of this — it answers from its own `$type` — so this costs
  a normal program nothing. Covered by `JsArrayTypeIdentityTests`.
- **A LINQ result answers `is IEnumerable<T>` from a recorded element type (`TransposeR.seqOf`).**
  The LINQ surface binds to linq.js, where one `Enumerable` constructor serves every element type, so a
  sequence registered only the non-generic `IEnumerable`: every `is IEnumerable<T>` of a LINQ result was
  false and `as IEnumerable<T>` was null. The emitter knows the element type statically, so the
  **outermost** call of a chain to an external `System.Linq` binding (and a query expression) is emitted
  as `TransposeR.seqOf(call, T)`, which records it on the sequence; an intermediate result is never a
  value, so it is not stamped (`Emitter.SequenceStamp.cs`). `Transpose.is` then compares it with .NET's
  rules — exact for a value type, covariant for a reference type (`Enumerable.$isEnumerableOf` in
  linq.js; a lookup enumerates `IGrouping`). A sequence nothing stamped — built by hand-written
  JavaScript, or a single group out of `GroupBy` — answers true for every `IEnumerable<T>`, as an untyped
  array does, because a lazy sequence cannot be run to look. `LinqSequenceTypeTestTests`.
- **A boxed numeric loses its exact type.** Every JS number is a double, so `(object)1 is double` is
  true and `objects.OfType<double>()` also matches the boxed `int`s. `long`/`ulong`/`decimal` are
  real runtime objects and are unaffected, as are reference types and structs.
- **A `long`/`ulong` in foreign JavaScript is a plain number (`Emitter.Foreign64.cs`).** tps.js models
  a 64-bit integer as a `System.Int64`/`UInt64` *object*, and that is right for every value Transpose
  produces and for the **base library**, which is where those two types are defined — `DateTime.Ticks`,
  `long.Parse`, `TimeSpan.Ticks` all hand back real instances and keep all 64 bits. It is *not* right
  for a slot backed by real JavaScript: a binding declares `Blob.size` as `ulong` because that is the
  nearest C# type for the spec's *unsigned long long*, but the browser returns a plain `number`. So a
  **member of an `[External]`/`[Scope]` type outside the base library, a member carrying its own
  `[External]`/`[Template]`, and any member of an `[ObjectLiteral]` type** (in every assembly — a
  literal *is* a plain JS object) is treated as unboxed: reads, comparisons and `+ - * / %` stay plain
  JS (`/` through `TransposeR.idiv`, which truncates as C# does), and the representation changes only
  at the boundary — lifted with `System.Int64(…)` into a managed `long` slot, a box, a BCL call, a
  pattern subject or a 64-bit receiver; read back with `.toNumber()` when a managed value is written
  into a foreign parameter, property or literal member.

  Two deliberate edges. **Bitwise and shift operators keep the boxed path** (JavaScript's are 32-bit,
  so `size & 0xF00000000` would silently lose the high word), as does a **constant outside
  ±2^53**, so `size == long.MaxValue` stays exact. And the cost: a value stored *into* a foreign slot
  above 2^53 rounds, because a JS number counts in ones only that far. For an external slot nothing is
  lost — the value arrived as a number. For an `[ObjectLiteral]` it would be a real loss, which is why
  a literal **declared in source** may no longer have a 64-bit member at all (see the next bullet);
  the literal path here serves the ones this compiler does not materialise — a binding library's
  `[External]` option bag, and a package built before that check existed. Covered end to end by
  `ForeignJs64BitTests`.
- **An `[ObjectLiteral]` member must hold a plain JavaScript value (`ObjectLiteralMemberScanner`).**
  Such an instance *is* a plain JS object — that is the whole point: it crosses into JSON and into
  hand-written JavaScript — so every field and property it declares is checked at its declaration and
  rejected with **TransposeR0004** when its type has no JavaScript representation of its own. Allowed:
  `bool`, `char`, `string`, `object`/`dynamic`, the numeric types up to 32 bits (`sbyte`…`uint`,
  `float`, `double`), an enum, `T?` and `T[]` of those, a delegate (a JS function — the callback slot
  every option bag has), and another `[ObjectLiteral]` type. Also allowed, because
  they are not tps.js objects at all: an `[External]`/`[Scope]` type **outside the base library**
  (a DOM node, a real JS Array — `Transpose.Core`'s `ReadOnlyArray`; the base library is the exception,
  since `DateTime`/`List<T>`/`decimal` are declared `[External]` *there* and ARE runtime instances), and
  the same thing spelled member by member — a type whose every constructor is `extern`/`[Template]`-bound
  and which has no storage of its own (Tesserae's `ReadOnlyArray<T>`, Curiosity's `UID128`: "instances
  will just be strings so far as the JS runtime is concerned"). Rejected: `long`/`ulong` (unwrapped to a
  plain number in a literal, so representable but silently lossy above 2^53 — the trade this replaces),
  `decimal`, `nint`/`nuint`, any other struct (`DateTime`, `Guid`, a ValueTuple, a user struct), and
  any non-literal class or interface (`List<T>`, a DTO). Only *slots* count — a static, a constant, an
  indexer, a computed property and a `[Template]`/`[Script]` getter (which computes a value from the
  object rather than reading one out of it) hold nothing in the object — and only on a type Transpose itself
  materialises: an `[External]`/`[Scope]`-projected literal (Howler's option bags, the DOM's dictionary
  types) describes an object that already exists in JavaScript, and its author decides what its slots
  hold. Covered by `ObjectLiteralMemberTypeTests`.
- **An `[ObjectLiteral]` type cannot be tested at run time (`ObjectLiteralTypeTestScanner`).** A
  literal IS a plain JavaScript object, so nothing at run time can tell one literal type from
  another, or from an object that was never a literal at all: `o is Other` is **true** for a `Lit`,
  `o as Other` hands back a non-null value, and `o is Derived` is true for a plain `Lit` — each of
  them the opposite of what .NET answers, in code that reads as if it were right. Every syntactic way
  of asking is therefore rejected with **TransposeR0005**: `is`, `as`, a declaration pattern
  (`is Lit l`), a type pattern (`is not Lit`, a `switch` arm — which parses as a *constant* pattern,
  so the syntax kind alone does not say which it is), a recursive pattern (`is Lit { X: 1 }`), and
  `is Lit[]` (testing an array tests every element with the same question). No structural rule would
  fix it — a `{}` deserialized into a literal whose only member is a `bool Flag` is a legitimate
  instance with `Flag == false` — and neither would tracking where the value came from: the examples
  above start from a literal Transpose itself built. **A cast is not a test and is not reported:**
  `(Lit)value`, `Script.Write<Lit>` and `.As<Lit>()` *assert* a type rather than asking about one,
  which is the right thing to say about a value whose shape you know and the runtime cannot check —
  reading a literal back out of JSON, or off a binding. That is the fix at every site this reports.
  The one sound test is kept: when the value's static type already converts to the target
  (`Lit x; x is Lit`, or a literal derived from it) the test can only be asking whether the value is
  null, and `Transpose.is(null, …)` answers false. Covered by `ObjectLiteralTypeTestTests`.
- **A `Script.Write` template is statements only where its value is discarded.** An expression-bodied
  lambda converted to a **void** delegate emits its body as a statement, like an expression-bodied
  void member already did (`IsVoidLambdaBody`, `Emitter.Expressions2.cs`); it used to be
  `return <body>;` always, so `viz => Script.Write("var g = {0}; g.f(); …", viz)` came out as
  `return var g = viz; …` — a syntax error that NUglify's recovery minified to `return;var g=…`,
  which runs nothing and throws nothing (curiosity-ai/graph-kit#53). Where the value **is** used —
  a returned lambda/member body, `return`, `let x =`, an argument or operand — the template stands
  where one expression belongs, so a `Script.Write<T>` whose template has code after a top-level
  `;` is rejected with **TransposeR0006** (`ScriptWriteValueScanner`); a trailing `;` is not a
  second statement. Write such a template as an IIFE or call it from a block body. Covered by
  `ScriptWriteBodyTests` and `JsMinifierTests.VoidLambdaScriptWriteTemplateRunsWholeWhenMinified`.
- **`dynamic` has no runtime overload resolver.** A generic call with a `dynamic` argument works when
  the method has one candidate (`Enumerable.Count(dyn)`); with numeric overloads to choose between
  (`Enumerable.Sum(dyn)`) there is no single binding and the emitted call does not exist.
- **The BCL's `ThrowHelper` messages are resource NAMES, not text.** `SR` is not ported, so a throw
  routed through `ThrowHelper.Throw*Exception(ExceptionResource.X)` reports "X" as its message where
  .NET reports a sentence. Sites whose message is user-facing (e.g. the duplicate key
  `ToDictionary` surfaces) call the keyed helper instead, which carries real text.
- **The modern LINQ surface lives in `EnumerableExtras` (done).** `Enumerable` is the external binding
  onto `linq.js`, whose API predates everything `System.Linq` gained after it, so those operators are
  implemented alongside it as plain transpiled C# in `BCL/Transpose.BCL/System/Linq/EnumerableExtras.cs`:
  `Append`, `Prepend`, `ToHashSet`, `Chunk`, `MinBy`, `MaxBy`, `DistinctBy`, `UnionBy`, `IntersectBy`,
  `ExceptBy`, `SkipLast`, `TakeLast`, `Order`, `OrderDescending`, `Index`, `CountBy`, `AggregateBy`,
  `TryGetNonEnumeratedCount`, `Shuffle`, `LeftJoin`, `RightJoin`, the tuple-returning `Zip` overloads,
  `ElementAt`/`ElementAtOrDefault` by `Index` / `Take` by `Range`, and the
  `FirstOrDefault`/`LastOrDefault`/`SingleOrDefault` overloads that take an explicit default (only for an
  `IEnumerable<T>` receiver — `EnumerableInstance`, what a chained query evaluates to, already binds those
  onto `linq.js`). Covered by `Linq/LinqModernOperatorTests`. `TryGetNonEnumeratedCount` carries the one
  documented difference: it answers true only for a real collection, where .NET also answers true for lazy
  operators whose count it can work out cheaply — false is a permitted answer, but it is not always the
  *same* answer.
- **Caller-information arguments are passed at the call site (`Emitter.CallerInfo.cs`).** An omitted
  argument for a `[CallerMemberName]`, `[CallerLineNumber]`, `[CallerFilePath]` or
  `[CallerArgumentExpression]` parameter is the constant Roslyn binds (`ArgumentKind.DefaultValue`), and
  is written into the emitted call, in every call shape (named, `params`, by-ref, extension, base and
  primary constructor initializers). Before, the callee's own default (usually null) arrived instead.
  `CallerInfoTests`.
- **A partial property runs its implementing half (`Emitter.BodyPart`).** The defining half of a C# 13
  partial property or indexer is the symbol `GetMembers` returns and every use binds to, and its
  accessors have no bodies, so reading its syntax made the property an auto-property: a plain slot, the
  implementation dropped. The auto-property and field-backed checks and the accessor emission read the
  implementing half instead. This is the shape source generators write. `PartialPropertyTests`.
- **A positional pattern over a hand-written `Deconstruct` calls it (`TransposeR.decon`).** The method
  comes from Roslyn's `IRecursivePatternOperation.DeconstructSymbol` — instance, extension, generic — and
  is run with one out-holder per position before the sub-patterns test the values; tuples and records
  still read their members directly. List patterns take their length/indexer/slice from
  `IListPatternOperation`, so they work over a string (`charCodeAt`), a span and a list as well as an
  array. `DeconstructAndListPatternTests`.
- **A struct operator that writes to its parameter gets a copy (`OperatorMutatesParameter`).** Operator
  operands are passed uncopied (`EmitOperatorOperand`), which is only sound while the operator does not
  write to its by-value parameter; one that does (assigns, steps, `ref`-passes it, or calls a method on
  it — a syntactic test that errs towards cloning) now receives `TransposeR.clone(operand)`, so
  `var old = c++` keeps the old value. `StructOperatorTests`.
- **Reference resolution beyond the NuGet cache** — `<Reference HintPath>` and `tps.json`
  `references`/`referencesPath` (partially covered by `--reference`).
- **MSBuild evaluation** stays deliberately shallow: `<Import>` is followed (see above) but
  conditions, arbitrary properties, `Directory.Build.props` and item metadata are not evaluated.
- **Resource globs recurse with `**` (done).** A `resources` group's `files` entry may use a `**` path
  segment — `assets/img/**`, or `assets/img/**/*.svg` to narrow it — and a copy-through group then
  reproduces the sub-folder each file was found in, both in the site it writes and in the package DLL
  it embeds (the sub-directory lands in the manifest entry's `Path`, and *also* qualifies its `Name`,
  which is the manifest key — two files sharing a leaf name in different folders would otherwise
  collapse onto one entry). A plain `*` still matches one directory, which is what every tps.json
  written so far means by it; and because .NET's own search patterns collapse `**` to `*`, an older
  compiler reads a recursive pattern as the non-recursive one rather than failing.

  This is the *only* channel a package has for its assets: a library that instead let MSBuild's
  `<None … CopyToOutputDirectory>` carry them ships fine inside its own repository — a content item
  flows across a `ProjectReference` — and silently ships nothing to anyone consuming it as a NuGet
  package, which does not pack `None` items. Curiosity.FrontEnd did exactly that, so every application
  built against the package was missing 243 icons/illustrations, both variable-font families and the
  favicon.
- **A package's own "copy my folder into the site" MSBuild target is performed too
  (`PackageBuildAssets`).** Tesserae.Monaco, Tesserae.Lauschwerk and Tesserae.ThreeD ship a folder in the
  package root and an `AfterTargets="Build"` target in `buildTransitive/` that copies it to
  `$(OutDir)/tps/assets/js/<name>` - deliberately not a `resources` group, because the bundle must be
  fetched on demand under the names it was authored with. MSBuild runs that target after `tps`; the
  in-process `Transpose.Compiler.Library` never runs MSBuild, so a workspace compiling its own front-end
  shipped a site with no `assets/js/monaco` (101 files), `lauschwerk` (16) or `threed` (2), and every code
  editor 404'd on `monaco.js`. The site build now reads each referenced package's `build/` and
  `buildTransitive/` `.targets` and performs the targets that have that one shape: after `Build`, an
  `ItemGroup` globbing a folder, and a `Copy` of `<dir>%(RecursiveDir)%(Filename)%(Extension)` into the
  site's `tps` folder. It evaluates only what those targets are written in (`$(Prop)`,
  `$([MSBuild]::NormalizeDirectory(...))`, `Exists()` and `==`/`!=` joined by `and`, `Include`/`Exclude`
  globs). **This is not an MSBuild engine, and it must not become one:** a target that uses anything else,
  or that writes anywhere but the site (a skill install into `.claude/`), is skipped whole and listed in the
  build log as `package assets skipped`, never half-applied. An `Error` guard (payload missing) means "nothing
  to copy", not a failed build. Files are recorded in the project's manifest, so dropping the reference
  prunes them, and an unchanged file is left alone (these are tens of megabytes). Under MSBuild the target
  then runs a second time over the same files, which `SkipUnchangedFiles` makes free. Covered by
  `PackageBuildAssetsTests`, and checked against the real packages: the same 119 files as the MSBuild-driven
  Release build of the Curiosity front-end.
- **Lazily-loaded modules (done).** `outputBy: "Module"` in a project's `tps.json` makes a site build
  emit one ES module per chunk (`chunks/c<hash>.mjs`) plus an entry module, and index.html carries a single
  `<script type="module">`. A **chunk is a strongly-connected component of the reference graph**
  `TypeRef` records while emitting each type — the smallest sound unit, because `Transpose.define`
  resolves `inherits` eagerly, so a per-class split cannot order a reference cycle. Components come
  out of Tarjan in reverse-topological order, so numbering them yields a DAG in which every import
  points at a lower index, which also makes the output deterministic. A `typeof` operand is the one
  reference that is *not* a dependency: it wants a Type object, which a stub answers for — **unless it
  is a constructed generic**, which has no object to point at (it is built by *applying* its
  definition, and applying a stub throws), so `typeof(Foo<Bar>)` records the definition and its
  arguments as hard references while `typeof(Foo)` and unbound `typeof(Foo<>)` stay soft. Chunks
  reachable from the entry point are imported by the entry module; the rest are declared to
  `Transpose.Modules`. See `Emitter.Modules.cs`, `ModuleEmitTests`, and **`TODO.modules.md`** §7a for
  what it measures (Tesserae's sample gallery: the app's initial payload 1,109 KB → 164 KB raw, all
  140 samples rendering identically).

  **A chunk is named after the hash of its own text** (`c<hash>.mjs` — the first 16 hex digits of the
  SHA-256 of the file, `ChunkLeafName`), so a rebuild renames exactly the chunks whose JavaScript
  changed: a chunk can be served immutably and a returning browser or CDN re-fetches only what really
  differs, with nothing to bust by hand. Two invariants that already held make it work — a chunk's
  text never mentions its *own* name (an import specifier is relative to the chunk *directory*, which
  is fixed before any hashing), and every import points at an earlier chunk, so hashing in index
  order always has a chunk's dependencies' final names in hand. Renaming a chunk therefore renames
  the chunks that import it, which is required rather than incidental: an unchanged importer would
  import a file that is no longer there. The hash is of the emitted text, not of the minified form a
  Release site serves — minification is later and deterministic, so it still identifies the served
  bytes — and the stale-output prune deletes a renamed chunk's predecessor with no extra machinery,
  because the site manifest already records what the previous build wrote. See **`TODO.modules.md`**
  §7i.

  Three things are load-bearing and were found by running it, not by reasoning: the entry module
  emits its **reflection metadata before the manifest** (`Modules.register` ends with a
  `Transpose.init()`, and `init` runs `Main` — anything after it would not exist yet); the stub
  swap lives in **`Transpose.define` itself** (`Class.set`), because a chunk can also be evaluated as
  a plain static import from another chunk, which never passes through the loader; and the metadata
  hand-off is keyed by type **name** (`Modules.$metaFor`) rather than held on the stub object, for the
  same reason.

  **A package splits too.** `--emit-package` emits chunks as well; a library has no entry point to be
  lazy relative to, so it defers everything (its eager set is just the chunks holding `[Ready]`
  handlers) and publishes a chunk map — emitted type name → chunk file — embedded as
  `Transpose.Modules.json` (embedded but *not* listed in `Transpose.Resources.json`, like the
  `BuildStamp`, so nothing extracts it into a site). Without an import, a reference into a library
  would land on its stub, which cannot be resolved synchronously. Covered by `ModulePackageTests`.

  **A cross-assembly import names the type, and the site resolves it.** A chunk file name is the hash
  of its own text, so a package that had written its dependency's file names into its own chunks went
  stale the moment that dependency shipped: `Tesserae.GraphKit` compiled against Tesserae 1.0 kept
  importing `../Tesserae/c0f13a9b….mjs`, Tesserae 1.1 no longer had that file, nothing about GraphKit
  had changed so nothing rebuilt it, and the app 404'd on the first screen that needed the chunk. So
  the emitter writes `import 'tps-type:tss.UI';` — the *type*, which does not move — and
  `ModuleLinker` (`Transpose.Compiler.Core`, driven by `OutputBuilder`) turns each placeholder into a
  path when the **site** is assembled, reading each reference's published chunk map and walking the
  assemblies in dependency order. The translator no longer reads those maps at all, so a compilation's
  output no longer depends on which build of a library is installed. Four consequences: a placeholder
  nothing in the site defines is simply dropped (the library was taken as a single bundle, so its code
  is already on the page); a file the link *changes* is renamed to the hash of its new text — and the
  rename cascades into its importers and the entry module's `Transpose.Modules.register` manifest —
  so a chunk URL still identifies its bytes; a package built before this existed carries real paths,
  matches no placeholder and passes through byte-identical; and the DLL always carries the placeholder
  form while the site always carries the linked one, which is what keeps a package a self-contained,
  version-independent artifact. `ModuleSpecifier` (`Transpose.Translator/Support`) owns the
  vocabulary — the prefix, the relative-path arithmetic, and a reader for a module's *leading* import
  block that works on minified text (a package embeds its chunks already minified). See
  `TODO.modules.md` §7j and `ModuleLinkTests`.

  A fourth load-bearing detail, found the same way as the three above: **a stub is retired in place,
  never deleted.** `Class.set` already copies the members of whatever previously occupied a type's
  global slot onto the new class — that is how a nested type registered onto a stub survives — and it
  has to survive *before* the define resolves `inherits`, because a type's own base can mention its
  nested type (`Nav : …<Nav.NavLink>`). So `$replaceStub` clears the stub markers and leaves the
  object where it is, keeping `$$name` (a caller holding the stub must still resolve by name) and
  setting `$retiredStub` for the redefinition check to look past.

  **A stub answers for a constructed generic too.** A base or interface reaches the manifest as either
  a name or `[definition, ...arguments]` (`["tss.CB$2", "tss.Avatar", "HTMLElement"]`), and the runtime
  *applies* the definition on the first read of the stub's `$$inherits`/`$interfaces`/`$allInterfaces`
  — never at `register` time, because a base may itself be a stub, and never caching a partial
  resolution, so a base whose module arrives later is picked up on the next question. Flattening it to
  `Foo$1` (all a `Transpose.unroll` path walk can express — a constructed generic deliberately gets no
  global slot) made `IsAssignableFrom(IFoo<Bar>, stub)` answer false, silently. This is *not*
  interface-only: a generic base class flattens the same way, and is the more common case
  (`ComponentBase<Self, THTML>`). An **open** base — `class Relay<T> : IHandler<T>` — has no argument
  to write down, so the spec is the bare definition and the runtime applies it to placeholder type
  parameters (`$applyOpen`), which is the shape a loaded type records: reporting the definition itself
  instead both over-matched an unbound `typeof(IFoo<>)` and left `GetInterfaces()` empty.
  `TODO.modules.md` §7c has the details, `LazyModuleActivatorTests` the coverage.

  **Reflection metadata names a constructed generic through the runtime.** Metadata is emitted once
  per assembly, *outside* the per-type walk, so its references never take part in chunking and nothing
  imports what they name. A plain type is fine (a stub answers); a constructed generic is built by
  applying its definition, so `MetaTypeName` routes a deferrable one through
  `Transpose.Modules.$metaType`, which answers with the stub until the module arrives. Its arguments
  recurse through `MetaTypeName` (the outer type is often an always-loaded BCL generic wrapping a
  deferred argument), and an external generic is only rebuilt when its emitted form really is an
  application — `Func<…>` binds to the JS global `Function`, and applying *that* calls the Function
  constructor, which compiles its arguments as source. Module mode only; a single-bundle build is
  byte-identical.

  **`[SkipTypeClustering]` keeps a static facade from fusing the library.** A chunk is an
  SCC, so a facade whose members construct half the library fuses that half into one chunk — the
  facade reaches every component and every component calls back into it. The attribute drops the edges
  *out of* the facade and attributes each member's dependencies to its callers, which is where a
  static method body actually runs. A package publishes those per-member sets keyed by
  documentation-comment id (`Transpose.SkipCluster.json`) so a consumer, which cannot see the facade's
  source, produces the same imports. Measured on Tesserae **master**, facade intact: the largest
  library chunk drops from 193 types / 1,612 KB to 5 types / 67 KB and the eager payload from
  2,304 KB to 1,055 KB raw — better than deleting the facade (1,788 KB), which is the invasive change
  it makes unnecessary. See `TODO.modules.md` §7e.

  Two edges of that move are load-bearing. Both fail at *runtime* (`… lives in module './chunks/…',
  which has not been loaded`) rather than at build time, which is why each was only found by applying
  the attribute to another facade and then clicking through the app:

  - **A call to another skipped member** — a sibling on the same facade, or a member of a second
    facade. Either way the callee's containing type is one whose edges are being dropped, so `A`
    calling `B` contributed only `B`'s return type, never what `B`'s own body constructs, and nothing
    imported it. `BuildSkipClusterDeps` therefore takes a **transitive closure over every skipped
    member** (a worklist fixpoint, because they freely form cycles) before attributing anything to a
    call site. The sibling half killed `#/home` (a route lambda calling `ShowHomeView`); the
    cross-facade half killed `App.Sidenav.Initialize` once `App` and `AppSidenav` were both
    attributed.
  - **Static state.** A static field/property initializer and a static constructor do not run with the
    member that happens to be called — but they do not run when the facade's chunk *evaluates* either.
    The runtime hangs `$staticInit` off the getter of the type's global slot (`Class.js`), so it fires
    the first time anything **reads** the class, which is a call site like any other. Those
    dependencies are therefore folded into every member's set. Keeping them on the facade instead is
    sound and rebuilds the very cycle the attribute exists to break: on the Curiosity front-end the
    app shell's static tables alone re-fused 170 types into one chunk.

  Measured on the Curiosity front-end, attributing `App`, `AppRouting`, `AppSidebar`, `AppSidenav` and
  `CommandManager`: the boot closure's single largest contributor drops from **768 of 782 chunks to
  11**, and the biggest chunk from 3,900 KB to 3,375 KB. What is left is a genuine view↔view cycle
  the attribute cannot help with — a route table that constructs its views synchronously — not a
  facade.

  **A second pass merges the components into chunks worth fetching.** An SCC is the smallest *sound*
  unit and a far too small *useful* one: Tesserae's gallery emitted 682 chunks with a **2.2 KB
  median**, half under 1 KB, so a screen needing twenty types paid twenty requests.
  `Emitter.ModuleChunks.cs` groups them by **load signature** — the set of roots (chunks nothing
  imports, i.e. what an application can ask for) that reach a chunk, which *is* its load condition —
  orders the classes reverse-topologically with a Jaccard-similarity tie-break so nearly-co-loaded
  classes end up adjacent, and cuts that sequence into contiguous buckets in a size band
  (`modules.minChunkSize`/`maxChunkSize` in tps.json, default **50–100 KB**; 0 restores one chunk per
  component). A bucket only spans a class boundary while it is under the minimum — that is the one
  place over-fetch is traded for size. **Sizes are exact**: bodies are emitted before chunking (which
  needs the graph the emit records), so nothing is estimated and nothing is emitted twice. The result
  is still a DAG by construction — `i → d` implies `sig(d) ⊇ sig(i)`, so the class graph is acyclic,
  and within a class members keep the first pass's already-topological index order — and the
  lower-index invariant is re-checked, falling back to the unmerged graph if it ever fails. The eager
  group is bucketed separately, so deferred code is never pulled into the initial payload.

  Measured: 682 → **56 chunks, 52 KB median**, all 132 samples rendering identically. The cost is
  entirely on the *package* side: the app's 161 → 18 chunks leaves its eager payload untouched,
  while the library's 521 → 38 raises it from 1,055 KB to 1,816 KB raw, because a package has no
  entry point and cannot see which of its chunks a consumer needs at start-up. With an oracle for
  that set the same pass gives 53 chunks *and* 1,055 KB raw / 160 KB gz, so the ceiling is the
  missing information. See `TODO.modules.md` §7g.

  **`tps.chunks.json` supplies that missing information by measurement.** The load signature — the
  set of roots that reach a chunk — is as good as static analysis gets at guessing what is fetched
  together, and it is still a guess: a screen showing a chart beside a table pulls two subtrees the
  reference graph has no reason to associate. A run of the real application knows exactly. The file
  lists one group of emitted type names per captured step (a route, a view, boot), the chunker
  propagates group membership down the dependency edges and folds it into the load signature as extra
  bits, and the existing coalescer does the rest — so the addition can only *refine* the partition,
  which is what keeps the pass's acyclicity argument intact. A group marked `"eager": true` becomes
  eager roots in a **package** build, which is the one thing a library genuinely cannot work out for
  itself.

  **A measured group outranks `maxChunkSize`.** The ceiling is a guess about what makes a request worth
  sending; a group is an observation that the running application fetched those chunks together, so a
  bucket is never flushed on size while it is inside a class the oracle contributed bits to. Splitting a
  group to respect the band would hand back exactly the extra requests the measurement existed to
  remove — and the larger the group, the likelier it matters. Everything else is unchanged: the
  class-boundary rule, the minimum, the eager pass, and the ceiling for chunks no capture grouped.

  **Parsing it never fails.** The file is generated from a running application and checked in beside
  code that keeps moving, so a stale group, a renamed type or a hand-broken comma costs the oracle a
  hint and never costs anyone a build: a malformed file reads as empty and an unmatched name is
  skipped. Covered by `ChunkOracleTests`.

  The capture itself needs `--no-chunk-coalescing` (or `TRANSPOSE_NO_CHUNK_COALESCING=1`, which
  reaches an MSBuild-driven build), which restores one chunk per component — 522 chunks at a 1.0 KB
  median for Tesserae, against 37 coalesced. That is the wrong thing to *serve* and the only thing
  worth *measuring*: a coalesced build has already made the grouping decision, so a capture of it can
  only confirm it. See the **`chunk-oracle`** skill for the whole loop.

  **`[ConstructsTypeArguments]` and `[NeverDefer]` cover the edge an activator hides.** The chunker
  records an edge exactly when a reference is *emitted*, so a reflection-driven deserializer defeats
  it: `JsonConvert.DeserializeObject<Order>(json)` emits nothing about `Order` a stub cannot answer,
  then walks its metadata and constructs it and every member type below it — and constructing a stub
  throws. `[ConstructsTypeArguments]` on the activating generic method puts the edge back at the
  **call site**, where the type argument is written down: the call records its type arguments and,
  transitively, everything reachable through the fields and properties reflection describes (through
  arrays and generic arguments, so a `List<Line>` member reaches `Line`) as dependencies of the type
  being emitted. The DTO is fetched with the code that deserializes it and stays deferred for
  everything else — the same move `[SkipTypeClustering]` makes, in the other direction. It is read on
  the method, on its containing type, or from the calling assembly
  (`[assembly: ConstructsTypeArguments(typeof(JsonConvert))]`), which is how an application marks an
  activator it does not own or that has not been re-released with the annotation.
  **`[NeverDefer]`** is the blunt fallback for what a call site cannot show — a `Type` *value*, a
  class resolved from a string: the type joins the eager roots, like the attribute classes the
  metadata constructs. The shipped JSON bindings carry the attribute — Newtonsoft's four
  `DeserializeObject<T>`/`DeserializeAnonymousType<T>` overloads and System.Text.Json's two
  `Deserialize<TValue>` overloads — so an application needs no declaration of its own. The attribute
  first shipped in `Transpose.BCL` 26.8.4102, so that is the floor those two packages need; they pin
  the current release like everything else here. See
  `Emitter.ReflectionDeps.cs`, `ModuleReflectionDepsTests` and `TODO.modules.md` §7h.

  **`[LoadsTypeArguments]` is the same attribute pointing the other way.** A generic call emits its
  type arguments — as a `{T}` template token, or as the leading arguments a generic method is threaded
  — and every emitted reference is an edge, so `Activator.CreateInstanceAsync<HomeView>()` pinned
  `HomeView`'s chunk into the caller's. That is exactly what the asynchronous activator exists to
  avoid: it fetches the module first, and a static edge to it leaves code that *looks* lazy and is
  not, with nothing failing to say so. The attribute wraps the type-argument emission in the same
  `_softRefDepth` scope `typeof` uses — the name is still written down, because the runtime needs it
  to know what to fetch, and a stub answers for it until the module arrives. `CreateInstanceAsync<T>()`
  and `Modules.LoadAsync<T>()` carry it; so should an application's own wrapper around them, which is
  an ordinary generic method and gets the identical treatment. Note the `Type`-valued overloads never
  needed it: `typeof(X)` was already soft, which is why only the generic form regressed.
  `ModuleEmitTests.LoadsTypeArguments*` covers both, plus the negative — an unannotated generic call
  still keeps its argument loadable, because a synchronous `Activator.CreateInstance<T>()` constructs
  it on the spot.

  Still single-bundle: `--incremental` (chunk assignment is a whole-program property — do not combine
  them yet) and watch mode.
- **The module runtime.** `Resources/Modules.js`
  provides `Transpose.Modules` — a registry of types whose JavaScript lives in a module that has not
  been fetched. `Modules.Register(manifest)` stubs each such type at the same global path and in the
  same assembly `$types` map a real `Transpose.define` would use, so `Assembly.GetTypes()`,
  `Type.Name`, `IsInterface`, `IsAssignableFrom`, `GetInterfaces` and the reflection metadata all keep
  working while the code is absent. `Modules.LoadAsync(type)` fetches it (default loader: a dynamic `import()`,
  built via `new Function` so `tps.js` stays parseable where one cannot be compiled;
  `Modules.SetLoader` substitutes another), and `Activator.CreateInstanceAsync` loads-then-constructs.
  The default loader hands `import()` an **absolute** URL (`Modules.$resolve`: against the `<script>`
  that loaded tps.js, else `document.baseURI`): a relative specifier resolves against the script that
  compiled the call, and Chromium reuses a compiled tps.js across same-site navigations when its text is
  identical, so a second site served by the same build in one tab imported the first site's chunks.
  **Using a deferred type synchronously cannot work** — fetching a module is asynchronous and C#
  construction is not — so `Transpose.createInstance` carries a stub guard that throws naming the
  module rather than failing obscurely. Covered by `LazyModuleActivatorTests`.

  A host can also drive this itself — `Modules.Register` takes a manifest from anywhere — which is how
  it was validated before the emitter half existed.
- **`Transpose.Require` is the one run-time loader (`Resources/Require.js`).** `Require.RequireAsync`
  fetches a script, an ES module or a stylesheet after the page has started — the "load this library
  the first time a chart is shown" case every application on Transpose had grown its own version of
  (Tesserae's `Require`, GraphKit's `GK.LoadAsync`, Curiosity's `ExternalLibraries`, Monaco's
  loader), each a `<script>` element and a slightly different set of things it got wrong. It picks the
  element from the URL (`.css` → a stylesheet link, `.mjs` → a module, anything else → a classic
  script; `RequireKind` says so explicitly for a module entry, which keeps the bundle's `.js` name),
  resolves the URL against `document.baseURI` first — so every spelling of one file is one entry, and
  a file index.html already carries is waited on rather than fetched again — shares one fetch between
  every caller, forgets a failed one so a later caller retries, and **falls back between the `.js` and
  `.min.js` spellings** of the same file. That last part is the run-time half of the variant rule
  above: a library published once cannot know which build is consuming it, so asking for either name
  has to work. Several URLs load in order, because a plugin has to arrive after the library it
  extends. Covered by `RequireLoaderTests`, which runs the real runtime against a DOM stub.

  **Everything it fetches is cache-busted per build.** A file `Require` loads is fetched by a URL the
  compiler does not version — `assets/js/graph-kit.min.js` is the same URL after the bytes behind it
  changed — so a browser or a CDN holding the previous copy has no reason to ask again. Every build
  therefore mints one token (`Transpose.Translator/Support/CacheBust.cs`) and stamps it into each
  assembly's prelude as `Transpose.Require.cacheBust("…")`, next to the `Transpose.assemblyVersion`
  call and in the entry module in module mode; the loader appends it as a query to every URL it
  injects (`my-library.min.js?1q9v3k2abc`, `Admin.js?v=7&1q9v3k2abc`). `TRANSPOSE_CACHE_BUST` pins the
  token, or switches busting off when set to empty/`0`/`none` — which is what a build whose output has
  to be **byte-identical** to a baseline's (the reproducibility gate under Performance above) sets.

  Three details are load-bearing. The token is registered **once per assembly**, not baked into each
  call site: the emitted JavaScript of a type is then the same build over build, which is what lets
  `--incremental` splice a cached type's JS back in, and a computed URL is busted as readily as a
  literal one. It is applied **at injection only** (`$inject`), never in what identifies a URL — so
  the shared-fetch table, `IsLoaded` and "index.html already carries this file" all keep working on
  the URL as it was asked for, and a token that moves between builds never turns one file into two
  entries. And it is minted **monotonically** (8 base-36 digits of the build time + 3 random), because
  a page carries several assemblies stamped at different times and loading in an order nobody
  controls: the runtime keeps the *greatest* token it is given, so the newest build on the page wins.
  The time stamp is what orders — the random tail only keeps two builds apart.
- **Wider `tps.json` surface** (outputBy, module formats, locales, before/after build, etc.).
- **Incremental compilation (done for body-level edits; on by default via the SDK).** `--incremental`
  reuses the previous build of a project: nothing at all is compiled when every input hashes the same
  (19× on tesserae), and an edit confined to method/accessor bodies keeps the cached JavaScript of every
  untouched type, the reflection metadata, the scanner's denied-name filter and (in Debug) the
  metadata-only assembly (~2×). A body-only edit in a referenced library leaves its consumers'
  compilation cached too, because a package DLL now carries a `.tpsmeta` sidecar hashing the *metadata*
  a consumer actually binds against. Output is byte-identical either way, gated in CI over eight edit
  shapes. The `tps` CLI still defaults to off; the SDK opts in. Remaining: re-emitting only the
  *dependent* types when a declaration changes. See **`TODO.incremental.md`**.
- **Watch mode (done).** `tps --watch` rebuilds a site whenever a source file changes — the root
  project's own sources and every project it transitively references (via
  `ProjectResolver.ReferencedProjectsInBuildOrder`), debounced so one save triggers one rebuild — and
  serves the assembled site over a Kestrel dev server (`--watch-port`, default 4300) started with
  `Microsoft.AspNetCore.App` as a `FrameworkReference` (no `Sdk.Web` switch needed). `OutputBuilder`
  gets an optional `liveReloadScript` inlined before `</body>`; it opens a websocket to
  `/__tps-livereload` and acts on the message (`reload` → reload the page, `css` → re-fetch the
  stylesheets), and a monotonic build version embedded in the script lets a reconnecting client (e.g. one
  whose reload navigation overlapped a second rebuild) catch up immediately instead of waiting on a
  broadcast it could otherwise miss.

  The split is deliberate: `WatchSession` (`Transpose.Compiler.Core`) is the whole engine — watchers,
  debounce, the change classification, the reload hub and the injected script — and
  `Transpose.Compiler/WatchMode.cs` is *only* the dev server (static files + the websocket endpoint), so
  a host with its own web server drives the identical loop through `TransposeWatcher`
  (`Transpose.Compiler.Library`). `curiosity-cli serve --watch` in the **mosaik** repo is that host.

  **A CSS-only change skips the compiler.** When every file in a debounced batch is a source of a
  stylesheet the last successful build already produced from disk (a `tps.json` `resources` group, in the
  root project or in any project it references), the site's CSS is re-copied — byte for byte what a full
  build would have written, via `OutputBuilder.CssResources`/`WriteCssResources` — and the page is told
  `css` rather than `reload`, so the running app keeps its state. Anything else is a real build: a new
  stylesheet adds a `<link>` to index.html, a deleted one has to remove it, and a `.cs`/`.csproj`/tps.json
  edit obviously needs compiling. The build version deliberately does **not** advance for a CSS update,
  because index.html was not rewritten.

  Covered end to end by `WatchModeTests` in its own **`Transpose.WatchMode.Tests`** project (a real
  `tps --watch` subprocess + headless Chromium via Playwright): editing both the root and a referenced
  project and asserting the page reloads itself — never calling `page.ReloadAsync()` — and editing a
  stylesheet and asserting the computed style changes while a value set on `window` survives, i.e. the
  page was *not* reloaded and `app.js` was not even rewritten.

- **Reading a package's embedded resources never loads it (`OutputBuilder.AssemblyResources`).** The site
  build reads each reference's embedded JS/CSS through Mono.Cecil, not `Assembly.LoadFrom`. Loading an
  assembly to read its resources is fine for a one-shot CLI and broken for anything long-running: the
  file stays locked for the process's lifetime, so the *next* rebuild of a referenced project fails to
  write its DLL (`IOException`, which is exactly what watch mode used to do on its second rebuild of a
  multi-project app), and resolution is by assembly identity, so a re-read of a rebuilt DLL silently
  returns the copy loaded the first time.
- **A reference assembly is read once per process (`CompilationBuilder.ReadReference`).** Roslyn decodes
  a reference's metadata, and caches the symbols it builds from it, against the `MetadataReference`
  **instance** — so a fresh one per compilation re-reads and re-decodes the whole assembly and holds
  the result in native memory the GC cannot account for or reclaim. Measured at ~12 MB per compilation
  for the 10.4 MB base library alone (300 translations: RSS 3.7 GB against a 337 MB managed heap, and
  an aggressive full collect gave back almost none of it), which is what walked the translator suite's
  test host into the container's 13 GB limit and had it OOM-killed with ~80 tests still to run. The
  references are therefore cached by path, and each is read with `CreateFromImage` rather than
  `CreateFromFile` so nothing keeps the file mapped — the locking failure the bullet above is about.
  The cache entry carries the file's length and last-write time, because the case that makes caching
  tempting to get wrong is watch mode rebuilding a referenced project's DLL between two compilations;
  a stale entry there would bind the previous build, silently. A one-shot `tps` build compiles once and
  neither gains nor loses. `MetadataReferenceCacheTests` covers all three properties.

A compilation server is still intentionally **out of scope** — though the measurements in
`TODO.incremental.md` say what it would be worth (the residual cost of an incremental build is almost
entirely Roslyn re-importing `Transpose.dll`'s metadata in a fresh process).

## Debugging, testing & auditing skills

Reusable workflows for working on the compiler live under `.claude/skills/` (auto-discovered by
Claude Code; read the `SKILL.md` directly in other contexts):

- **`transpose-debugging`** — set up the emit→Node→native-.NET loop (`scripts/setup-toolkit.sh` builds
  the Release translator + the `/tmp` emit/JSON/dump runners) and inspect/reproduce how a C# snippet
  compiles. Start here for any "what/why does Transpose emit X?" question. Captures the stale-build
  and runner-rebuild pitfalls.
- **`transpose-h5-audit`** — systematically hunt behavioural divergences against the proven-correct
  **h5** baseline, using the Curiosity front-end (in the *mosaik* repo) as the corpus. Includes the
  h5-JS corpus extraction, the "diverges from BOTH native AND h5" rule, the checklist areas, and the
  Newtonsoft JSON runner.
- **`transpose-runtime-and-bcl`** — rebuild the runtime (`--build-runtime`), add/modify BCL APIs
  (extern+`[Template]`+`Resources/*.js` vs. real C# in a non-external class + a `tps.json` bundle
  entry), and add/run regression tests in `EmitRegressionTests.cs`.
- **`transpose-performance`** — measure and improve *build* performance: the `tps-bench` harness
  (CPU-score-normalised, clean-slate scenarios), `--timing`, dotnet-trace allocation/CPU profiles, and
  the correctness gate that keeps emitted output byte-identical. Captures the measurement traps on this
  hardware (the host drifts 20–40%, so never trust a single run) and the cost structure of a build.
- **`write-changelog`** — produce the weekly, user-facing changelog for the whole product: read the
  week's `master` commits, classify them into the six product categories, fetch the published NuGet
  versions, and write `.changelog/<yy.M>/<yy.M.compilerBuild>.md` plus `.changelog/CurrentVersion`.
  Also mirrors the entry into the public docs site (`documentation/transpose/changelog/`) in Neko's
  changelog markup. Captures the NuGet-registry quirks (the flat-container index 404s for these ids;
  the response carries a BOM) and the fact that Transpose's changelog history starts at the week of
  2026-07-13 — anything earlier is h5.

## The changelog

`.changelog/` holds one user-facing file per week, named by the release revision it corresponds to
(`<yy.M>/<yy.M.compilerBuild>.md`, anchored on the newest `Transpose.Compiler` build in that week),
plus a `CurrentVersion` file carrying the current `yy.M` calendar version for the next release to
stamp. Both are produced by the **`write-changelog`** skill — read it before writing one by hand, and
mirror any new entry into `documentation/transpose/changelog/` so docs.curiosity.ai stays in sync.

## Conventions when editing

- Emitted JS identifiers use the `Transpose` global and `TransposeR` helpers; keep new emit code and
  the `tps.shim.js` in sync.
- Attribute-match string literals in the emitter (`"Transpose.TemplateAttribute"`, etc.) must match
  the C# namespaces in `Transpose.BCL`.
- The base assembly name is `Transpose`; `TransposeNaming.IsTransposeRuntimeAssembly` treats
  `Transpose` and `Transpose.*` as runtime/BCL packages (fixed JS names), distinct from user
  libraries compiled with `--emit-package`.
- Do not blanket-replace `h5`/`H5` — non-library tokens (HTML tags, hash locals) must be preserved.
- **Never emit a raw `(() => { … })()` wrapper.** Where a C# expression needs statements to emit (out/ref
  holders, object initializers, reordered named arguments, building a concrete collection, a throw
  expression), go through `OpenIife`/`CloseIife` (`Emitter.Expressions2.cs`) and pass the syntax that will
  be emitted *inside* the wrapper. If that syntax contains an `await`, the arrow must be `async` and the
  call awaited — a bare `await` in a plain arrow is a JavaScript **syntax** error, so one such expression
  makes the entire bundle fail to parse. `EmitRegressionTests.NoPlainArrowIifeWrapsAnAwait` guards this.

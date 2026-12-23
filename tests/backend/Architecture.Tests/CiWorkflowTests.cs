using System.Text;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;
using YamlDotNet.RepresentationModel;

namespace SirketKarnesi.Architecture.Tests;

/// <summary>
/// Spec 0004 (B-11): the clean-build smoke job and its script. The job's shape is read from the
/// workflow; what only the script holds (no-cache build, project-name guard) from its text.
/// </summary>
public sealed partial class CiWorkflowTests
{
    private const string Workflow = ".github/workflows/check.yml";
    private const string Script = "scripts/smoke";
    private static readonly string[] ComposeVariables =
        ["POSTGRES_PASSWORD", "APP_MIGRATOR_PASSWORD", "APP_RUNTIME_PASSWORD", "AUTH_TOKEN_KEY", "AUTH_DIGEST_KEY"];

    [Fact]
    public void Smoke_job_runs_on_main_and_pull_requests_only()
    {
        var job = Job("smoke");
        Scalar(job, "if").ShouldBe("github.event_name == 'pull_request' || github.ref == 'refs/heads/main'");
        Scalar(job, "runs-on").ShouldBe("ubuntu-latest");
        Scalar(job, "timeout-minutes").ShouldBe("20");
        job.Children.ContainsKey(new YamlScalarNode("needs")).ShouldBeFalse("the smoke job runs beside check, not after it");
        Steps(job).ShouldContain(step => Scalar(step, "run") == "./scripts/smoke");
    }

    [Fact]
    public void Smoke_job_has_read_only_permission_and_no_secret()
    {
        var root = Root();
        Canonical(root.Children[new YamlScalarNode("permissions")]).ShouldBe("{contents:read}");
        var job = Job("smoke");
        job.Children.ContainsKey(new YamlScalarNode("permissions")).ShouldBeFalse("the job inherits contents: read");
        Canonical(job).ShouldNotContain("secrets.", Case.Insensitive);
        Canonical(job).ShouldNotContain("github.token", Case.Insensitive);
        Repository.Read(Script).ShouldNotContain("secrets.", Case.Insensitive);
    }

    [Fact]
    public void Smoke_job_builds_without_cache_and_cleans_up_always()
    {
        var script = Repository.Read(Script);
        script.ShouldMatch(@"docker compose --profile tools build --no-cache --pull");
        script.ShouldMatch(@"down -v --remove-orphans");

        var cleanup = Steps(Job("smoke")).Single(step => Scalar(step, "if") == "always()");
        Scalar(cleanup, "timeout-minutes").ShouldBe("5");
        Scalar(cleanup, "run").ShouldBe("docker compose --profile tools down -v --remove-orphans");
        var env = (YamlMappingNode)cleanup.Children[new YamlScalarNode("env")];
        Scalar(env, "COMPOSE_PROJECT_NAME").ShouldBe("smoke");
        foreach (var name in ComposeVariables)
        {
            Scalar(env, name).ShouldBe("unused", $"{name} is a placeholder, never a secret");
        }
    }

    [Fact]
    public void Smoke_script_refuses_the_human_project_name()
    {
        var script = Repository.Read(Script);
        var guard = script.IndexOf("sirket-karnesi", StringComparison.Ordinal);
        guard.ShouldBeGreaterThan(0, "the script refuses the human's project name");
        var export = script.IndexOf("export COMPOSE_PROJECT_NAME", StringComparison.Ordinal);
        export.ShouldBeGreaterThan(guard);
        var trap = FirstTrap().Match(script);
        trap.Success.ShouldBeTrue();
        trap.Index.ShouldBeGreaterThan(export, "no cleanup may run before the project name is forced");
        script.ShouldNotMatch(@"(?m)^\s*set\s+-[a-z]*x");
    }

    [Fact]
    public void Existing_jobs_keep_their_shape()
    {
        var before = Load(Before);
        var now = Root();
        foreach (var key in new[] { "name", "on", "permissions", "concurrency" })
        {
            Canonical(now.Children[new YamlScalarNode(key)]).ShouldBe(Canonical(before.Children[new YamlScalarNode(key)]), key);
        }

        var jobsBefore = (YamlMappingNode)before.Children[new YamlScalarNode("jobs")];
        foreach (var (name, job) in jobsBefore.Children)
        {
            Canonical(Job(((YamlScalarNode)name).Value!)).ShouldBe(Canonical(job), ((YamlScalarNode)name).Value);
        }
    }

    private static YamlMappingNode Root() => Load(Repository.Read(Workflow));

    private static YamlMappingNode Load(string yaml)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        return (YamlMappingNode)stream.Documents[0].RootNode;
    }

    private static YamlMappingNode Job(string name) =>
        (YamlMappingNode)((YamlMappingNode)Root().Children[new YamlScalarNode("jobs")]).Children[new YamlScalarNode(name)];

    private static IEnumerable<YamlMappingNode> Steps(YamlMappingNode job) =>
        ((YamlSequenceNode)job.Children[new YamlScalarNode("steps")]).Children.Cast<YamlMappingNode>();

    private static string? Scalar(YamlMappingNode node, string key) =>
        node.Children.TryGetValue(new YamlScalarNode(key), out var value) ? ((YamlScalarNode)value).Value : null;

    /// <summary>Comments and layout aside, the node as one line.</summary>
    private static string Canonical(YamlNode node)
    {
        var text = new StringBuilder();
        Write(node, text);
        return text.ToString();
    }

    private static void Write(YamlNode node, StringBuilder text)
    {
        switch (node)
        {
            case YamlScalarNode scalar:
                text.Append(scalar.Value);
                break;
            case YamlSequenceNode sequence:
                text.Append('[');
                foreach (var child in sequence.Children)
                {
                    Write(child, text);
                    text.Append(',');
                }

                text.Append(']');
                break;
            case YamlMappingNode mapping:
                text.Append('{');
                foreach (var (key, value) in mapping.Children)
                {
                    Write(key, text);
                    text.Append(':');
                    Write(value, text);
                    text.Append(',');
                }

                text.Length -= text[^1] == ',' ? 1 : 0;
                text.Append('}');
                break;
        }
    }

    [GeneratedRegex(@"(?m)^\s*trap\s")]
    private static partial Regex FirstTrap();

    /// <summary>The workflow as shipped with spec 0002 (8f1d0e8): the four jobs spec 0004 must keep.</summary>
    private const string Before = """
        name: check
        on:
          push:
            branches: ['**']   # with tags-ignore alone, GitHub would run on no branch push
            tags-ignore: ['spec/**', 'adr/**']   # number reservations (scripts/number), not releases
          pull_request:        # public repo: never pull_request_target (docs/security.md, Secrets)

        permissions:
          contents: read

        concurrency:
          group: ${{ github.workflow }}-${{ github.ref }}
          cancel-in-progress: ${{ github.ref != 'refs/heads/main' }}   # keep every main run as evidence

        jobs:
          doctor:
            runs-on: ubuntu-latest
            timeout-minutes: 10
            steps:
              - uses: actions/checkout@v4
                with:
                  fetch-depth: 0   # doctor diffs specs/done/ against the PR's merge-base; a shallow clone has no base
              # scripts/ci is the same verification on every host or none (docs/ci/README.md). A pull request
              # compares with origin/<its base> (GITHUB_BASE_REF); a push with the default branch, whatever
              # its name (actions/checkout leaves no origin/HEAD). Empty on pull_request = unset.
              - name: Workspace health and self-test (doctor --strict, then selftest)
                env:
                  ANEW_TARGET_REF: ${{ github.event_name == 'push' && format('origin/{0}', github.event.repository.default_branch) || '' }}
                run: ./scripts/ci doctor selftest

          check:
            runs-on: ubuntu-latest   # also the reference runner for k6 latency thresholds (docs/testing.md)
            timeout-minutes: 30
            env:
              DOTNET_CLI_USE_MSBUILD_SERVER: '0'      # resource hygiene: no MSBuild server (Known trap T11)
              DOTNET_CLI_TELEMETRY_OPTOUT: '1'
              TESTCONTAINERS_RYUK_DISABLED: 'true'    # resource hygiene: fixtures dispose containers (T7)
              CI_REFERENCE_RUNNER: '1'                # k6 latency thresholds are enforced only here
            steps:
              - uses: actions/checkout@v4
              # Toolchain: activated by the walking skeleton (global.json and src/frontend/package.json
              # do not exist before it; the setup steps skip until then).
              - uses: actions/setup-dotnet@v4
                if: hashFiles('global.json') != ''
                with:
                  global-json-file: global.json
                  cache: true
                  cache-dependency-path: '**/packages.lock.json'
              - uses: actions/setup-node@v4
                if: hashFiles('src/frontend/package.json') != ''
                with:
                  node-version: 24
              - name: Enable corepack (pnpm pinned by package.json packageManager)
                if: hashFiles('src/frontend/package.json') != ''
                run: corepack enable
              - name: Install k6
                if: hashFiles('scripts/load') != ''
                uses: grafana/setup-k6-action@v1
              # CI always runs the full contract (docs/testing.md); --fast is for the inner loop only.
              - name: Verification contract (full profile)
                run: ./scripts/ci check

          # ANEW core: scripts/selftest asserts this job exists (CI wiring, spec 0021). This project has no
          # extensions/vscode/, so every step after the checkout skips; keep it, do not delete it.
          extension:
            runs-on: ubuntu-latest
            timeout-minutes: 10
            defaults:
              run:
                working-directory: extensions/vscode
            steps:
              - uses: actions/checkout@v4
              # a project that adopted ANEW (scripts/adopt) has no extensions/: the job passes without it
              - uses: actions/setup-node@v4
                if: hashFiles('extensions/vscode/package.json') != ''
                with:
                  node-version: 24
              - name: Install (dev dependencies only)
                if: hashFiles('extensions/vscode/package.json') != ''
                run: npm ci
              - name: Typecheck and tests (the integration tests run the real scripts/status and scripts/gate)
                if: hashFiles('extensions/vscode/package.json') != ''
                run: npm test
              - name: Package the .vsix
                if: hashFiles('extensions/vscode/package.json') != ''
                run: npm run package

          gitleaks:
            runs-on: ubuntu-latest
            timeout-minutes: 10
            steps:
              - uses: actions/checkout@v4
                with:
                  fetch-depth: 0
              - name: Secret scan (gitleaks)
                uses: gitleaks/gitleaks-action@v2
                env:
                  GITHUB_TOKEN: ${{ secrets.GITHUB_TOKEN }}
        """;
}

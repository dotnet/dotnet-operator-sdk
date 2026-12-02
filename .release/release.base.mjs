const isStableRelease = process.env.SEMANTIC_RELEASE_STABLE === "true";
// The migration guide has one page per major version; the PR check requires the page of the next one.
export const migrationGuide = {
  page: (major) => `docs/docs/operator/help/migration/v${major}.mdx`,
  url: (major) => `https://dotnet.github.io/dotnet-operator-sdk/docs/operator/help/migration/v${major}`,
};

// Conventional Commits requires the BREAKING CHANGE footer in upper case, but the parser default ignores case,
// so a description line starting with "Breaking change" would trigger a major release.
const parserOpts = {
  notesPattern: (keywords) => new RegExp(`^[\\s|*]*(${keywords})[:\\s]+(.*)`),
};

// Every release with breaking changes links the migration guide page of its major version.
const linkMigrationGuide = (context) => {
  const breakingChanges = context.noteGroups?.find((group) => group.title === "BREAKING CHANGES");
  const major = Number.parseInt(context.version, 10);

  if (breakingChanges) {
    breakingChanges.notes.unshift({
      text: `See the [migration guide](${migrationGuide.url(major)}) for upgrading from v${major - 1} to v${major}.`,
    });
  }

  return context;
};

export default {
  debug: true,
  plugins: [
    [
      "@semantic-release/commit-analyzer",
      {
        preset: "conventionalcommits",
        parserOpts,
        releaseRules: [{ type: "deps", scope: "core", release: "patch" }],
      },
    ],
    [
      "@semantic-release/release-notes-generator",
      {
        preset: "conventionalcommits",
        presetConfig: {
          types: [
            { type: "feat", section: "Features" },
            { type: "fix", section: "Bug Fixes" },
            { type: "perf", section: "Performance Improvements" },
            { type: "deps", section: "Dependencies" },
            { type: "revert", section: "Reverts" },
            { type: "docs", section: "Documentation" },
            { type: "style", section: "Styles", hidden: true },
            { type: "chore", section: "Miscellaneous Chores", hidden: true },
            { type: "refactor", section: "Code Refactoring", hidden: true },
            { type: "test", section: "Tests", hidden: true },
            { type: "build", section: "Build System", hidden: true },
            { type: "ci", section: "Continuous Integration", hidden: true },
          ],
        },
        parserOpts,
        writerOpts: {
          finalizeContext: linkMigrationGuide,
        },
      },
    ],
    [
      "semantic-release-net",
      {
        sources: [
          {
            url: "https://api.nuget.org/v3/index.json",
            apiKeyEnvVar: "NUGET_API_KEY",
          },
        ],
      },
    ],
    [
      "@semantic-release/github",
      {
        successComment: isStableRelease ? undefined : false,
        successCommentCondition: isStableRelease
          ? "<% return Boolean(issue.pull_request); %>"
          : false,
        failComment: false,
        releasedLabels: isStableRelease ? ["released"] : false,
        assets: [
          {
            path: "src/**/bin/Release/**/*.nupkg",
          },
        ],
      },
    ],
  ],
};

import prismTheme from "./src/prism-theme.js";

/** @type {import('@docusaurus/types').Config} */
const config = {
  title: "KubeOps - Kubernetes Operators in .NET",
  tagline: "A .NET SDK for building Kubernetes operators",
  favicon: "img/favicon.svg",

  future: {
    v4: true,
  },

  url: "https://dotnet.github.io",
  baseUrl: "/dotnet-operator-sdk/",

  organizationName: "dotnet",
  projectName: "dotnet-operator-sdk",

  onBrokenLinks: "throw",
  onBrokenAnchors: "throw",

  i18n: {
    defaultLocale: "en",
    locales: ["en"],
  },

  presets: [
    [
      "classic",
      {
        docs: {
          sidebarPath: "./sidebars.js",
          editUrl: "https://github.com/dotnet/dotnet-operator-sdk/tree/main/docs/",
        },
        blog: false,
        theme: {
          // IBM Plex is self-hosted, so pages load no fonts from third parties.
          customCss: [
            require.resolve("@fontsource/ibm-plex-sans/400.css"),
            require.resolve("@fontsource/ibm-plex-sans/400-italic.css"),
            require.resolve("@fontsource/ibm-plex-sans/600.css"),
            require.resolve("@fontsource/ibm-plex-mono/400.css"),
            require.resolve("@fontsource/ibm-plex-mono/500.css"),
            "./src/css/custom.css",
          ],
        },
      },
    ],
  ],

  markdown: {
    mermaid: true,
    hooks: {
      onBrokenMarkdownLinks: 'warn',
    },
  },

  plugins: [
    [
      "@docusaurus/plugin-client-redirects",
      {
        // Keep old URLs working after pages moved between categories.
        redirects: [
          { from: "/docs/operator/advanced-configuration", to: "/docs/operator/configuration" },
          { from: "/docs/operator/caching", to: "/docs/operator/configuration/reconciliation/caching" },
          { from: "/docs/operator/logging", to: "/docs/operator/observability/logging" },
          { from: "/docs/operator/metrics", to: "/docs/operator/observability/metrics" },
          { from: "/docs/operator/aspire-kubernetes-model", to: "/docs/operator/build-and-deploy/aspire/kubernetes-operator-model" },
          { from: "/docs/operator/utilities", to: "/docs/operator/configuration/lifecycle/crd-installer" },
          { from: "/docs/operator/examples", to: "/docs/operator/getting-started/examples" },
          { from: "/docs/operator/events", to: "/docs/operator/building-blocks/events" },
          { from: "/docs/operator/cli", to: "/docs/operator/build-and-deploy/cli" },
          { from: "/docs/operator/build-customization", to: "/docs/operator/build-and-deploy/build-customization" },
          { from: "/docs/operator/configuration/generation-customization", to: "/docs/operator/build-and-deploy/generation-customization" },
          { from: "/docs/operator/rbac", to: "/docs/operator/build-and-deploy/rbac" },
          { from: "/docs/operator/deployment", to: "/docs/operator/build-and-deploy/deployment" },
          { from: "/docs/operator/aspire", to: "/docs/operator/build-and-deploy/aspire" },
          { from: "/docs/operator/aspire/kubernetes-operator-model", to: "/docs/operator/build-and-deploy/aspire/kubernetes-operator-model" },
          { from: "/docs/operator/troubleshooting", to: "/docs/operator/help/troubleshooting" },
          { from: "/docs/operator/migration", to: "/docs/operator/help/migration" },
          { from: "/docs/operator/configuration/reconcile-strategy", to: "/docs/operator/configuration/reconciliation/reconcile-strategy" },
          { from: "/docs/operator/configuration/watch-strategy", to: "/docs/operator/configuration/reconciliation/watch-strategy" },
          { from: "/docs/operator/configuration/queue-strategy", to: "/docs/operator/configuration/reconciliation/queue-strategy" },
          { from: "/docs/operator/configuration/parallel-reconciliation", to: "/docs/operator/configuration/reconciliation/parallel-reconciliation" },
          { from: "/docs/operator/configuration/external-triggers", to: "/docs/operator/configuration/reconciliation/external-triggers" },
          { from: "/docs/operator/configuration/caching", to: "/docs/operator/configuration/reconciliation/caching" },
          { from: "/docs/operator/configuration/leader-election", to: "/docs/operator/configuration/lifecycle/leader-election" },
          { from: "/docs/operator/configuration/finalizer-lifecycle", to: "/docs/operator/configuration/lifecycle/finalizer-lifecycle" },
          { from: "/docs/operator/configuration/crd-installer", to: "/docs/operator/configuration/lifecycle/crd-installer" },
          { from: "/docs/operator/configuration/registration-validation", to: "/docs/operator/configuration/lifecycle/registration-validation" },
          { from: "/docs/operator/configuration/field-manager", to: "/docs/operator/configuration/api-client/field-manager" },
          { from: "/docs/operator/configuration/user-agent", to: "/docs/operator/configuration/api-client/user-agent" },
        ],
      },
    ],
  ],

  themes: [
    "@docusaurus/theme-mermaid",
    [
      require.resolve("@easyops-cn/docusaurus-search-local"),
      /** @type {import("@easyops-cn/docusaurus-search-local").PluginOptions} */
      ({
        hashed: true,
        language: ["en"],
        indexPages: true,
        indexBlog: false,
      }),
    ],
  ],

  themeConfig: {
    // Link preview (Open Graph / Twitter card), exported from the social preview design at 1280 x 640.
    image: "img/social-card.png",
    navbar: {
      title: "KubeOps",
      logo: {
        alt: "dotnet-operator-sdk Logo",
        src: "img/logo.svg",
        srcDark: "img/logo-dark.svg",
      },
      items: [
        {
          type: "docSidebar",
          position: "left",
          label: "Documentation",
          sidebarId: "operator",
        },
        {
          type: "docSidebar",
          position: "left",
          label: "Packages",
          sidebarId: "packages",
        },
        {
          href: "https://dotnetfoundation.org/about/policies/code-of-conduct",
          label: "Code of Conduct",
          position: "left",
        },
        {
          href: "https://discord.gg/ucUcxpPW8P",
          label: "Discord",
          position: "right",
        },
        {
          href: "https://github.com/dotnet/dotnet-operator-sdk",
          label: "GitHub",
          position: "right",
        },
      ],
    },
    footer: {
      style: "dark",
      copyright: `${new Date().getFullYear()} - KubeOps Maintainers.`,
      links: [
        {
          title: "Docs",
          items: [
            {
              label: "Documentation",
              to: "/docs/operator",
            },
            {
              label: "Packages",
              to: "/docs/packages",
            },
          ],
        },
        {
          title: "Community",
          items: [
            {
              label: "Issues",
              href: "https://github.com/dotnet/dotnet-operator-sdk/issues",
            },
            {
              label: "Security",
              href: "https://github.com/dotnet/dotnet-operator-sdk/security",
            },
            {
              label: "Discord",
              href: "https://discord.gg/ucUcxpPW8P",
            },
          ],
        },
        {
          items: [
            {
              html: `
              <div>
                <a href="https://dotnetfoundation.org" target="_blank" rel="noreferrer noopener" style="display: inline-block;" aria-label="Supported by the .NET Foundation">
                  <img src="https://raw.githubusercontent.com/dotnet-foundation/swag/refs/heads/main/logo/dotnetfoundation_v4.svg" alt="Supported by the .NET Foundation" width="160" height="160" />
                </a>
              </div>
              <div>Supported by the <a class="kubeops-foundation-link" href="https://dotnetfoundation.org">.NET Foundation</a></div>
              `,
            },
          ],
        },
      ],
    },
    prism: {
      theme: prismTheme,
      darkTheme: prismTheme,
      additionalLanguages: ["csharp", "bash"],
    },
    // The options apply to both color modes; the node colors live in custom.css.
    mermaid: {
      theme: { light: "neutral", dark: "dark" },
      options: { fontSize: 15 },
    },
  },
};

export default config;

import { useEffect, useState } from "react";
import Link from "@docusaurus/Link";
import useDocusaurusContext from "@docusaurus/useDocusaurusContext";
import CodeBlock from "@theme/CodeBlock";
import Heading from "@theme/Heading";
import Layout from "@theme/Layout";

import styles from "./index.module.css";

const installCommand = "dotnet add package KubeOps.Operator";
const discordUrl = "https://discord.gg/ucUcxpPW8P";
const githubUrl = "https://github.com/dotnet/dotnet-operator-sdk";

const loop = [
  {
    title: "Watch",
    text: "KubeOps watches the API server for your entities and skips events where the spec did not change.",
    link: "/docs/operator/configuration/reconciliation/watch-strategy",
  },
  {
    title: "Queue",
    text: "Changes land in a timed queue. A requeue from your controller schedules the entity again.",
    link: "/docs/operator/configuration/reconciliation/queue-strategy",
  },
  {
    title: "Reconcile",
    text: "Your controller brings the cluster to the desired state; finalizers clean up before deletion.",
    link: "/docs/operator/building-blocks/controllers",
  },
];

const entries = [
  { title: "Getting Started", text: "Create a project, define an entity and run your first operator.", link: "/docs/operator/getting-started" },
  { title: "Building Blocks", text: "Entities, controllers, finalizers, webhooks and events.", link: "/docs/category/building-blocks" },
  { title: "Configuration", text: "Reconcile and queue strategies, leader election, caching.", link: "/docs/operator/configuration" },
  { title: "Build & Deploy", text: "Generate CRDs and RBAC with the CLI, deploy the operator.", link: "/docs/category/build--deploy" },
  { title: "Testing", text: "Unit tests for controllers and integration tests against a cluster.", link: "/docs/category/testing" },
  { title: "Packages", text: "What each KubeOps NuGet package contains and when you need it.", link: "/docs/packages" },
];

// The cube logo, 48 px variant: filled faces with open joints, C# in the nut.
function Logo({ className }) {
  return (
    <svg className={className} viewBox="0 0 56 56" fill="currentColor" aria-hidden="true">
      <polygon points="28,6.53 44.55,15.99 39.27,18.97 28,12.46 16.73,18.97 11.45,15.99" />
      <polygon points="9.2,19.77 14.54,22.78 14.54,35.77 25.8,42.27 25.8,48.21 9.2,38.72" />
      <polygon points="46.8,19.77 46.8,38.72 30.2,48.21 30.2,42.27 41.46,35.77 41.46,22.78" />
      <polygon
        points="28,19.4 35.45,23.7 35.45,32.3 28,36.6 20.55,32.3 20.55,23.7"
        fill="none"
        stroke="currentColor"
        strokeWidth="2.8"
        strokeLinejoin="round"
      />
      <text x="28" y="30.4" textAnchor="middle" className={styles.logoText}>
        C#
      </text>
    </svg>
  );
}

function InstallCommand() {
  const [copied, setCopied] = useState(false);

  // Reset the label after two seconds; the cleanup drops the timer when the page is left earlier.
  useEffect(() => {
    if (!copied) {
      return undefined;
    }
    const timer = setTimeout(() => setCopied(false), 2000);
    return () => clearTimeout(timer);
  }, [copied]);

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(installCommand);
      setCopied(true);
    } catch {
      // Clipboard access denied: the command stays visible to copy by hand.
    }
  };

  return (
    <button type="button" className={styles.install} onClick={copy} aria-label={`Copy: ${installCommand}`}>
      <code>{installCommand}</code>
      <span className={styles.installState} aria-live="polite">
        {copied ? "Copied" : "Copy"}
      </span>
    </button>
  );
}

const sample = `[EntityRbac(typeof(V1DemoEntity), Verbs = RbacVerb.All)]
public sealed class DemoController
    : IEntityController<V1DemoEntity>
{
    public Task<ReconciliationResult<V1DemoEntity>>
        ReconcileAsync(V1DemoEntity entity, CancellationToken ct)
    {
        // bring the cluster to the desired state
        return Task.FromResult(ReconciliationResult<V1DemoEntity>
            .Success(entity, TimeSpan.FromMinutes(5)));
    }

    public Task<ReconciliationResult<V1DemoEntity>>
        DeletedAsync(V1DemoEntity entity, CancellationToken ct)
        => Task.FromResult(
            ReconciliationResult<V1DemoEntity>.Success(entity));
}`;

function Hero() {
  return (
    <header className={styles.hero}>
      <div className={`container ${styles.heroGrid}`}>
        <div className={styles.heroText}>
          <div className={styles.brand}>
            <Logo className={styles.brandLogo} />
            <span>KubeOps</span>
          </div>
          <Heading as="h1" className={styles.title}>
            <span>Watch.</span> <span>Queue.</span> <span>Reconcile.</span>
          </Heading>
          <p className={styles.tagline}>The operator SDK for .NET: you write the controller, KubeOps runs the loop.</p>
          <InstallCommand />
          <div className={styles.actions}>
            <Link className={styles.buttonPrimary} to="/docs/operator/getting-started">
              Get started
            </Link>
            <Link className={styles.buttonSecondary} to={githubUrl}>
              GitHub
            </Link>
          </div>
        </div>
        <CodeBlock language="csharp" title="DemoController.cs" className={styles.code}>
          {sample}
        </CodeBlock>
      </div>
    </header>
  );
}

function Loop() {
  return (
    <section className={`${styles.section} ${styles.sectionAlt}`}>
      <div className="container">
        <Heading as="h2" className={styles.sectionTitle}>
          How it works
        </Heading>
        <ol className={styles.loop}>
          {loop.map((step, index) => (
            <li key={step.title} className={styles.step}>
              <span className={styles.stepNumber}>{String(index + 1).padStart(2, "0")}</span>
              <Heading as="h3" className={styles.stepTitle}>
                {step.title}
              </Heading>
              <p className={styles.stepText}>{step.text}</p>
              <Link to={step.link} className={styles.stepLink}>
                Learn more<span className={styles.srOnly}> about {step.title}</span>
              </Link>
            </li>
          ))}
        </ol>
      </div>
    </section>
  );
}

function Entries() {
  return (
    <section className={styles.section}>
      <div className="container">
        <Heading as="h2" className={styles.sectionTitle}>
          Explore the docs
        </Heading>
        <div className={styles.entries}>
          {entries.map((entry) => (
            <Link key={entry.title} to={entry.link} className={styles.entry}>
              <span className={styles.entryTitle}>{entry.title}</span>
              <span className={styles.entryText}>{entry.text}</span>
            </Link>
          ))}
        </div>
      </div>
    </section>
  );
}

function Community() {
  return (
    <section className={styles.community}>
      <div className={`container ${styles.communityGrid}`}>
        <div>
          <Heading as="h2" className={styles.communityTitle}>
            Questions, ideas, a bug?
          </Heading>
          <p className={styles.communityText}>
            Talk to the maintainers and other operator authors on Discord, or open an issue on GitHub.
          </p>
        </div>
        <div className={styles.actions}>
          <Link className={styles.buttonPrimary} to={discordUrl}>
            Join the Discord
          </Link>
          <Link className={styles.buttonSecondary} to={`${githubUrl}/issues`}>
            Open an issue
          </Link>
        </div>
      </div>
    </section>
  );
}

export default function Home() {
  const { siteConfig } = useDocusaurusContext();
  return (
    <Layout title={siteConfig.title} description={siteConfig.tagline}>
      <Hero />
      <main>
        <Loop />
        <Entries />
        <Community />
      </main>
    </Layout>
  );
}

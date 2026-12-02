import React from "react";
import Link from "@docusaurus/Link";
import styles from "./styles.module.css";

/** A short lead below the page title: what the page is about, in one or two sentences. */
export function Lead({ children }) {
  return <div className={styles.lead}>{children}</div>;
}

/** The key facts of a page as a grid of small cards. Children are <Fact> elements. */
export function AtAGlance({ children }) {
  return <div className={styles.glance}>{children}</div>;
}

/** One card of <AtAGlance>: a short label and one or two lines of content. */
export function Fact({ label, children }) {
  return (
    <div className={styles.fact}>
      <div className={styles.factLabel}>{label}</div>
      <div className={styles.factBody}>{children}</div>
    </div>
  );
}

/** Wraps a Markdown ordered list and renders it as numbered steps. */
export function Steps({ children }) {
  return <div className={styles.steps}>{children}</div>;
}

/** Cards that link to the pages a reader typically needs next. */
export function NextSteps({ items }) {
  return (
    <div className={styles.next}>
      {items.map((item) => (
        <Link key={item.href} to={item.href} className={styles.card}>
          <span className={styles.cardTitle}>{item.title} →</span>
          <span className={styles.cardText}>{item.description}</span>
        </Link>
      ))}
    </div>
  );
}

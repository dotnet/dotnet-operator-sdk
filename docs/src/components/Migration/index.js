import React from "react";
import styles from "./styles.module.css";

const labels = {
  build: "Build error",
  runtime: "Runtime error",
  behaviour: "Behaviour change",
};

/** How a breaking change shows up after the upgrade: `build`, `runtime` or `behaviour`. */
export function Impact({ kind }) {
  if (!labels[kind]) {
    throw new Error(`Unknown impact "${kind}", expected one of ${Object.keys(labels).join(", ")}.`);
  }

  return <span className={`${styles.chip} ${styles[kind]}`}>{labels[kind]}</span>;
}

/** The package and the impact of a breaking change, shown below its heading. */
export function Affects({ package: name, impact }) {
  return (
    <div className={styles.affects}>
      <span className={`${styles.chip} ${styles.package}`}>{name}</span>
      <Impact kind={impact} />
    </div>
  );
}

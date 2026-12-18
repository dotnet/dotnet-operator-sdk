// Code block colors of the KubeOps theme. The colors are CSS variables from src/css/custom.css, so one theme
// serves both color modes: keywords in the accent color, strings and numbers as the one warm contrast, comments
// muted.

const theme = {
  plain: { color: "var(--kubeops-text)", backgroundColor: "var(--kubeops-code)" },
  styles: [
    {
      types: ["comment", "prolog", "doctype", "cdata"],
      style: { color: "var(--kubeops-code-comment)", fontStyle: "italic" },
    },
    {
      types: ["keyword", "builtin", "tag", "atrule", "important", "selector"],
      style: { color: "var(--kubeops-accent)" },
    },
    {
      types: ["string", "char", "attr-value", "regex", "url", "inserted", "number", "boolean", "constant", "symbol"],
      style: { color: "var(--kubeops-code-literal)" },
    },
    {
      types: ["class-name", "function", "attr-name", "property"],
      style: { color: "var(--kubeops-code-name)", fontWeight: "500" },
    },
    { types: ["punctuation", "operator"], style: { color: "var(--kubeops-code-punctuation)" } },
    { types: ["deleted"], style: { color: "var(--kubeops-danger-label)" } },
  ],
};

export default theme;

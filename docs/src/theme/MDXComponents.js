// Components available in every MDX page without an import.
import MDXComponents from "@theme-original/MDXComponents";
import TabItem from "@theme/TabItem";
import Tabs from "@theme/Tabs";
import { Affects, Impact } from "@site/src/components/Migration";
import { AtAGlance, Fact, Lead, NextSteps, Steps } from "@site/src/components/Page";

export default {
  ...MDXComponents,
  Affects,
  AtAGlance,
  Fact,
  Impact,
  Lead,
  NextSteps,
  Steps,
  TabItem,
  Tabs,
};

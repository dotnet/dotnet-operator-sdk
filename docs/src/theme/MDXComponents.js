// Components available in every MDX page without an import.
import MDXComponents from "@theme-original/MDXComponents";
import TabItem from "@theme/TabItem";
import Tabs from "@theme/Tabs";
import { Affects, Impact } from "@site/src/components/Migration";

export default {
  ...MDXComponents,
  Affects,
  Impact,
  TabItem,
  Tabs,
};

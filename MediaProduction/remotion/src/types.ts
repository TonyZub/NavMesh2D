export type BenchmarkCardProps = {
  verified: boolean;
  heading: string;
  primaryMetric: string;
  secondaryMetric: string;
  environment: string;
  sourceNote: string;
};

export type SmokeRenderProps = {
  schemaVersion: 1;
  fixtureLabel: string;
  sourceClipPublicPath: string;
  sourceFps: 30 | 60;
  outputFps: 30 | 60;
  durationInFrames: number;
  title: string;
  subtitle: string;
  captionLines: string[];
  benchmarkCard: BenchmarkCardProps;
};

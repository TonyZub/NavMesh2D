export type DiagnosticSlide = {
  label: string;
  publicPath: string;
};

export type LaunchSegmentRenderProp = {
  id: string;
  demoId: string;
  startFrame: number;
  endFrame: number;
  sourcePath: string;
  sourceKind: "video" | "image";
  sourceFps: number;
  sourceInFrame: number;
  sourceOutFrame: number;
  speed: number;
  speedLabel: string;
  holdEndFrames: number;
  title: string;
  layout: "full-bleed" | "editor-inset" | "split-screen" | "benchmark-card" | "outro-card";
  captionPosition: "bottom" | "top";
  evidenceIds: string[];
  diagnosticSlides?: DiagnosticSlide[];
};

export type LaunchCaptionRenderProp = {
  id: string;
  segmentId: string;
  startFrame: number;
  endFrame: number;
  startMs: number;
  endMs: number;
  text: string;
  lines: string[];
  position: "bottom" | "top";
};

export type LaunchBenchmarkCardProp = {
  verified: boolean;
  heading: string;
  primaryMetric: string;
  secondaryMetric: string;
  tertiaryMetric: string;
  testsLine: string;
  environment: string;
  sourceNote: string;
};

export type LaunchRenderProps = {
  schemaVersion: 1;
  runId: string;
  storyboardId: string;
  fps: 30 | 60;
  width: number;
  height: number;
  totalFrames: number;
  voiceMode: "none" | "elevenlabs" | "local";
  segments: LaunchSegmentRenderProp[];
  captions: LaunchCaptionRenderProp[];
  benchmarkCard: LaunchBenchmarkCardProp;
  outro: {
    projectName: string;
    tagline: string;
    license: string;
    repoUrl: string;
    unityBadge: string;
  };
  showSafeAreaDebug?: boolean;
};

export type BenchmarkStillProps = {
  schemaVersion: 1;
  backgroundPublicPath: string;
  backgroundKind: "video" | "image";
  backgroundFrame: number;
  benchmarkCard: LaunchBenchmarkCardProp;
  title: string;
  subtitle: string;
};

export type EditorWorkflowStillProps = {
  schemaVersion: 1;
  title: string;
  subtitle: string;
  unityBadge: string;
  sceneGraphPublicPath: string;
  sceneCaption: string;
  navigationWindowPublicPath: string;
  surfaceInspectorPublicPath: string;
};

export type InspectorColumnProp = {
  badge: string;
  title: string;
  subtitle: string;
  accentColor: string;
  imagePublicPath: string;
};

export type InspectorShowcaseStillProps = {
  schemaVersion: 1;
  title: string;
  subtitle: string;
  unityBadge: string;
  columns: InspectorColumnProp[];
};

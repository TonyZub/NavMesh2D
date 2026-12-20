import React from "react";
import { AbsoluteFill, Img, OffthreadVideo, interpolate, staticFile, useCurrentFrame, useVideoConfig } from "remotion";
import type { LaunchBenchmarkCardProp, LaunchRenderProps, LaunchSegmentRenderProp } from "../launchTypes";
import { FeatureTitle } from "./FeatureTitle";
import { LaunchBenchmarkCard } from "./LaunchBenchmarkCard";
import { OutroCard } from "./OutroCard";

export const DemoSequence: React.FC<{
  segment: LaunchSegmentRenderProp;
  benchmarkCard: LaunchBenchmarkCardProp;
  outro: LaunchRenderProps["outro"];
}> = ({ segment, benchmarkCard, outro }) => {
  const frame = useCurrentFrame();
  const { fps } = useVideoConfig();
  const duration = segment.endFrame - segment.startFrame;

  // Remotion OffthreadVideo startFrom is in composition FPS frames, NOT source FPS frames!
  const startFromOutputFrames = Math.round((segment.sourceInFrame / segment.sourceFps) * fps);
  const endAtOutputFrames = Math.max(
    startFromOutputFrames + 1,
    Math.round((segment.sourceOutFrame / segment.sourceFps) * fps),
  );

  const hasDiagnosticSlides =
    segment.layout === "editor-inset" &&
    Array.isArray(segment.diagnosticSlides) &&
    segment.diagnosticSlides.length >= 2;

  const renderBackground = () => {
    if (hasDiagnosticSlides && segment.diagnosticSlides) {
      const slides = segment.diagnosticSlides;
      const slideLen = duration / slides.length;
      const activeIdx = Math.min(slides.length - 1, Math.floor(frame / slideLen));
      const zoom = interpolate(frame, [0, duration], [1.0, 1.035], {
        extrapolateLeft: "clamp",
        extrapolateRight: "clamp",
      });

      return (
        <AbsoluteFill style={{ backgroundColor: "#090E18", overflow: "hidden" }}>
          {slides.map((slide, idx) => {
            const slideStart = idx * slideLen;
            const slideOpacity =
              idx === 0
                ? 1
                : interpolate(frame, [slideStart - 8, slideStart + 8], [0, 1], {
                    extrapolateLeft: "clamp",
                    extrapolateRight: "clamp",
                  });
            return (
              <AbsoluteFill key={slide.publicPath} style={{ opacity: slideOpacity }}>
                <Img
                  src={staticFile(slide.publicPath)}
                  style={{
                    width: "100%",
                    height: "100%",
                    objectFit: "cover",
                    transform: `scale(${zoom})`,
                  }}
                />
              </AbsoluteFill>
            );
          })}

          {/* Crisp diagnostic stage indicator badge (top-right) */}
          <div
            style={{
              position: "absolute",
              top: 64,
              right: 80,
              backgroundColor: "rgba(9, 14, 24, 0.88)",
              border: "2px solid rgba(56, 189, 248, 0.50)",
              borderRadius: 12,
              padding: "12px 22px",
              fontFamily: "'JetBrains Mono', monospace",
              fontSize: 22,
              fontWeight: 600,
              color: "#7DD3FC",
              boxShadow: "0 10px 26px rgba(0, 0, 0, 0.45)",
            }}
          >
            {slides[activeIdx]?.label}
          </div>
        </AbsoluteFill>
      );
    }

    if (segment.sourceKind === "image") {
      const zoom = interpolate(frame, [0, duration], [1.0, 1.04], {
        extrapolateLeft: "clamp",
        extrapolateRight: "clamp",
      });
      return (
        <AbsoluteFill style={{ overflow: "hidden" }}>
          <Img
            src={staticFile(segment.sourcePath)}
            style={{
              width: "100%",
              height: "100%",
              objectFit: "cover",
              transform: `scale(${zoom})`,
            }}
          />
        </AbsoluteFill>
      );
    }

    return (
      <AbsoluteFill>
        <OffthreadVideo
          src={staticFile(segment.sourcePath)}
          startFrom={startFromOutputFrames}
          endAt={endAtOutputFrames}
          playbackRate={segment.speed}
          muted
          style={{ width: "100%", height: "100%", objectFit: "cover" }}
        />
      </AbsoluteFill>
    );
  };

  return (
    <AbsoluteFill style={{ backgroundColor: "#090E18" }}>
      {renderBackground()}

      {/* Subtle gradient scrims to protect title and subtitle legibility without washing out gameplay */}
      <AbsoluteFill
        style={{
          background:
            segment.layout === "outro-card"
              ? "rgba(9, 14, 24, 0.62)"
              : segment.layout === "benchmark-card"
                ? "linear-gradient(180deg, rgba(9,14,24,0.45) 0%, rgba(9,14,24,0.28) 50%, rgba(9,14,24,0.68) 100%)"
                : "linear-gradient(180deg, rgba(9,14,24,0.34) 0%, rgba(9,14,24,0.0) 24%, rgba(9,14,24,0.0) 70%, rgba(9,14,24,0.58) 100%)",
        }}
      />

      {segment.layout !== "outro-card" ? (
        <FeatureTitle
          title={segment.title}
          speedLabel={segment.speedLabel}
          isHook={segment.id === "hook"}
        />
      ) : null}

      {segment.layout === "benchmark-card" ? (
        <div
          style={{
            position: "absolute",
            top: 180,
            right: 80,
          }}
        >
          <LaunchBenchmarkCard data={benchmarkCard} />
        </div>
      ) : null}

      {segment.layout === "outro-card" ? <OutroCard outro={outro} /> : null}
    </AbsoluteFill>
  );
};

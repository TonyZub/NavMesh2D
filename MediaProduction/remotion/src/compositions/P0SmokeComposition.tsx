import React from "react";
import { AbsoluteFill, OffthreadVideo, interpolate, staticFile, useCurrentFrame, useVideoConfig } from "remotion";
import { LOCAL_FONT_FACES_CSS } from "../fonts";
import type { SmokeRenderProps } from "../types";
import { BenchmarkCard } from "./BenchmarkCard";

export const P0SmokeComposition: React.FC<SmokeRenderProps> = (props) => {
  const frame = useCurrentFrame();
  const { durationInFrames, fps } = useVideoConfig();

  const headerOpacity = interpolate(frame, [0, 8], [0, 1], {
    extrapolateLeft: "clamp",
    extrapolateRight: "clamp",
  });

  const cardTranslateY = interpolate(frame, [0, 12], [18, 0], {
    extrapolateLeft: "clamp",
    extrapolateRight: "clamp",
  });

  const elapsedSec = (frame / fps).toFixed(2);

  return (
    <AbsoluteFill style={{ backgroundColor: "#0B101C", fontFamily: "'Inter', sans-serif" }}>
      <style>{LOCAL_FONT_FACES_CSS}</style>

      {/* Synthetic 60 FPS test fixture source clip */}
      {props.sourceClipPublicPath ? (
        <AbsoluteFill>
          <OffthreadVideo
            src={staticFile(props.sourceClipPublicPath)}
            muted
            style={{ width: "100%", height: "100%", objectFit: "cover" }}
          />
        </AbsoluteFill>
      ) : null}

      {/* Dark translucent scrim for guaranteed >= 4.5:1 text contrast */}
      <AbsoluteFill
        style={{
          background:
            "linear-gradient(180deg, rgba(11,16,28,0.68) 0%, rgba(11,16,28,0.34) 45%, rgba(11,16,28,0.82) 100%)",
        }}
      />

      {/* Top safe-area row (64px top, 80px horizontal margins) */}
      <div
        style={{
          position: "absolute",
          top: 64,
          left: 80,
          right: 80,
          display: "flex",
          justifyContent: "space-between",
          alignItems: "flex-start",
          gap: 32,
          opacity: headerOpacity,
        }}
      >
        {/* Feature title block */}
        <div
          style={{
            maxWidth: 960,
            backgroundColor: "rgba(11, 16, 28, 0.86)",
            border: "2px solid rgba(148, 163, 184, 0.35)",
            borderRadius: 16,
            padding: "24px 32px",
          }}
        >
          <div
            style={{
              display: "inline-block",
              backgroundColor: "#F59E0B",
              color: "#0B101C",
              fontFamily: "'JetBrains Mono', monospace",
              fontSize: 20,
              fontWeight: 700,
              letterSpacing: "0.06em",
              padding: "6px 14px",
              borderRadius: 8,
              marginBottom: 14,
            }}
          >
            {props.fixtureLabel}
          </div>

          <div
            style={{
              fontSize: 56,
              fontWeight: 700,
              lineHeight: 1.12,
              color: "#FFFFFF",
              marginBottom: 10,
            }}
          >
            {props.title}
          </div>

          <div
            style={{
              fontSize: 28,
              fontWeight: 400,
              lineHeight: 1.3,
              color: "#E2E8F0",
            }}
          >
            {props.subtitle}
          </div>

          <div
            style={{
              marginTop: 14,
              fontFamily: "'JetBrains Mono', monospace",
              fontSize: 20,
              color: "#94A3B8",
            }}
          >
            {`OUT FRAME ${String(frame).padStart(3, "0")}/${durationInFrames} · ${elapsedSec}s · ${props.sourceFps}→${props.outputFps} FPS CFR`}
          </div>
        </div>

        {/* Data-driven BenchmarkCard */}
        <div style={{ transform: `translateY(${cardTranslateY}px)` }}>
          <BenchmarkCard data={props.benchmarkCard} />
        </div>
      </div>

      {/* Bottom safe-area 2-line English subtitle panel */}
      <div
        style={{
          position: "absolute",
          bottom: 64,
          left: 80,
          right: 80,
          display: "flex",
          justifyContent: "center",
        }}
      >
        <div
          style={{
            maxWidth: 1600,
            backgroundColor: "rgba(11, 16, 28, 0.90)",
            border: "2px solid rgba(248, 250, 252, 0.22)",
            borderRadius: 16,
            padding: "22px 40px",
            textAlign: "center",
            boxShadow: "0 12px 32px rgba(0, 0, 0, 0.50)",
          }}
        >
          {props.captionLines.slice(0, 2).map((line, index) => (
            <div
              key={index}
              style={{
                fontFamily: "'Inter', sans-serif",
                fontSize: 44,
                fontWeight: 600,
                lineHeight: 1.28,
                color: "#F8FAFC",
              }}
            >
              {line}
            </div>
          ))}
        </div>
      </div>
    </AbsoluteFill>
  );
};

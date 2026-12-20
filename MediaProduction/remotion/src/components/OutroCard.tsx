import React from "react";
import { interpolate, useCurrentFrame } from "remotion";
import type { LaunchRenderProps } from "../launchTypes";

export const OutroCard: React.FC<{ outro: LaunchRenderProps["outro"] }> = ({ outro }) => {
  const frame = useCurrentFrame();
  const opacity = interpolate(frame, [0, 12], [0, 1], {
    extrapolateLeft: "clamp",
    extrapolateRight: "clamp",
  });
  const scale = interpolate(frame, [0, 12], [0.97, 1], {
    extrapolateLeft: "clamp",
    extrapolateRight: "clamp",
  });

  return (
    <div
      style={{
        position: "absolute",
        top: 150,
        left: 80,
        right: 80,
        display: "flex",
        justifyContent: "center",
        opacity,
        transform: `scale(${scale})`,
      }}
    >
      <div
        style={{
          width: 1180,
          backgroundColor: "rgba(9, 14, 24, 0.92)",
          border: "2px solid rgba(56, 189, 248, 0.60)",
          borderRadius: 24,
          padding: "46px 56px",
          textAlign: "center",
          boxShadow: "0 24px 60px rgba(0, 0, 0, 0.60)",
        }}
      >
        <div
          style={{
            display: "inline-block",
            backgroundColor: "rgba(56, 189, 248, 0.16)",
            border: "1px solid rgba(56, 189, 248, 0.45)",
            borderRadius: 999,
            padding: "8px 22px",
            fontFamily: "'JetBrains Mono', monospace",
            fontSize: 22,
            fontWeight: 600,
            color: "#7DD3FC",
            marginBottom: 20,
          }}
        >
          {outro.unityBadge}
        </div>

        <div
          style={{
            fontFamily: "'Inter', sans-serif",
            fontSize: 64,
            fontWeight: 700,
            lineHeight: 1.12,
            color: "#FFFFFF",
            marginBottom: 16,
          }}
        >
          {outro.projectName}
        </div>

        <div
          style={{
            fontFamily: "'Inter', sans-serif",
            fontSize: 30,
            fontWeight: 400,
            lineHeight: 1.35,
            color: "#CBD5E1",
            marginBottom: 28,
          }}
        >
          {outro.tagline}
        </div>

        <div
          style={{
            display: "inline-block",
            backgroundColor: "#0EA5E9",
            color: "#090E18",
            fontFamily: "'JetBrains Mono', monospace",
            fontSize: 34,
            fontWeight: 700,
            padding: "16px 36px",
            borderRadius: 14,
            marginBottom: 20,
          }}
        >
          {outro.repoUrl}
        </div>

        <div
          style={{
            fontFamily: "'Inter', sans-serif",
            fontSize: 24,
            fontWeight: 600,
            color: "#6EE7B7",
          }}
        >
          {outro.license}
        </div>
      </div>
    </div>
  );
};

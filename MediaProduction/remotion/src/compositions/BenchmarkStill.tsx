import React from "react";
import { AbsoluteFill, Img, OffthreadVideo, staticFile } from "remotion";
import { LaunchBenchmarkCard } from "../components/LaunchBenchmarkCard";
import { LOCAL_FONT_FACES_CSS } from "../fonts";
import type { BenchmarkStillProps } from "../launchTypes";

export const BenchmarkStill: React.FC<BenchmarkStillProps> = (props) => {
  return (
    <AbsoluteFill style={{ backgroundColor: "#090E18", fontFamily: "'Inter', sans-serif" }}>
      <style>{LOCAL_FONT_FACES_CSS}</style>

      {props.backgroundPublicPath ? (
        <AbsoluteFill>
          {props.backgroundKind === "image" ? (
            <Img
              src={staticFile(props.backgroundPublicPath)}
              style={{ width: "100%", height: "100%", objectFit: "cover" }}
            />
          ) : (
            <OffthreadVideo
              src={staticFile(props.backgroundPublicPath)}
              startFrom={props.backgroundFrame}
              muted
              style={{ width: "100%", height: "100%", objectFit: "cover" }}
            />
          )}
        </AbsoluteFill>
      ) : null}

      <AbsoluteFill
        style={{
          background:
            "linear-gradient(135deg, rgba(9,14,24,0.78) 0%, rgba(9,14,24,0.58) 50%, rgba(9,14,24,0.82) 100%)",
        }}
      />

      <div
        style={{
          position: "absolute",
          top: 64,
          left: 80,
          right: 80,
          bottom: 64,
          display: "flex",
          flexDirection: "column",
          justifyContent: "space-between",
        }}
      >
        <div>
          <div
            style={{
              fontFamily: "'Inter', sans-serif",
              fontSize: 54,
              fontWeight: 700,
              color: "#FFFFFF",
              marginBottom: 10,
            }}
          >
            {props.title}
          </div>
          <div
            style={{
              fontFamily: "'Inter', sans-serif",
              fontSize: 28,
              fontWeight: 400,
              color: "#CBD5E1",
            }}
          >
            {props.subtitle}
          </div>
        </div>

        <div style={{ display: "flex", justifyContent: "center", alignItems: "center" }}>
          <LaunchBenchmarkCard data={props.benchmarkCard} wide />
        </div>

        <div
          style={{
            display: "flex",
            justifyContent: "space-between",
            fontFamily: "'JetBrains Mono', monospace",
            fontSize: 22,
            color: "#94A3B8",
          }}
        >
          <span>Platform Navigation 2D · Unity 6 (6000.3.10f1)</span>
          <span>github.com/TonyZub/NavMesh2D</span>
        </div>
      </div>
    </AbsoluteFill>
  );
};

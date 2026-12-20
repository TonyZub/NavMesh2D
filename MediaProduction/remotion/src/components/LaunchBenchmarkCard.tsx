import React from "react";
import type { LaunchBenchmarkCardProp } from "../launchTypes";

export const LaunchBenchmarkCard: React.FC<{
  data: LaunchBenchmarkCardProp;
  wide?: boolean;
}> = ({ data, wide = false }) => {
  return (
    <div
      style={{
        width: wide ? 1040 : 860,
        backgroundColor: "rgba(9, 14, 24, 0.92)",
        border: "2px solid rgba(56, 189, 248, 0.60)",
        borderRadius: 20,
        padding: wide ? "36px 44px" : "28px 34px",
        color: "#F8FAFC",
        boxShadow: "0 20px 48px rgba(0, 0, 0, 0.55)",
      }}
    >
      <div
        style={{
          fontFamily: "'Inter', sans-serif",
          fontSize: wide ? 26 : 22,
          fontWeight: 700,
          letterSpacing: "0.07em",
          textTransform: "uppercase",
          color: "#38BDF8",
          marginBottom: 14,
        }}
      >
        {data.heading}
      </div>

      {data.verified ? (
        <>
          <div
            style={{
              fontFamily: "'JetBrains Mono', monospace",
              fontSize: wide ? 40 : 34,
              fontWeight: 700,
              lineHeight: 1.22,
              color: "#FFFFFF",
              marginBottom: 10,
              whiteSpace: "nowrap",
            }}
          >
            {data.primaryMetric}
          </div>

          <div
            style={{
              fontFamily: "'JetBrains Mono', monospace",
              fontSize: wide ? 30 : 26,
              fontWeight: 600,
              lineHeight: 1.28,
              color: "#6EE7B7",
              marginBottom: data.tertiaryMetric ? 10 : 16,
              whiteSpace: "nowrap",
            }}
          >
            {data.secondaryMetric}
          </div>

          {data.tertiaryMetric ? (
            <div
              style={{
                fontFamily: "'JetBrains Mono', monospace",
                fontSize: wide ? 24 : 22,
                fontWeight: 400,
                lineHeight: 1.3,
                color: "#BAE6FD",
                marginBottom: 18,
              }}
            >
              {data.tertiaryMetric}
            </div>
          ) : null}

          <div
            style={{
              borderTop: "1px solid rgba(148, 163, 184, 0.30)",
              paddingTop: 14,
              marginBottom: data.testsLine ? 12 : 0,
            }}
          >
            <div
              style={{
                fontFamily: "'Inter', sans-serif",
                fontSize: wide ? 22 : 20,
                fontWeight: 400,
                color: "#E2E8F0",
                marginBottom: 6,
              }}
            >
              {data.environment}
            </div>
            <div
              style={{
                fontFamily: "'JetBrains Mono', monospace",
                fontSize: wide ? 18 : 17,
                color: "#94A3B8",
              }}
            >
              {data.sourceNote}
            </div>
          </div>

          {data.testsLine ? (
            <div
              style={{
                display: "inline-block",
                marginTop: 8,
                backgroundColor: "rgba(16, 185, 129, 0.16)",
                border: "1px solid rgba(52, 211, 153, 0.45)",
                borderRadius: 10,
                padding: "8px 16px",
                fontFamily: "'Inter', sans-serif",
                fontSize: wide ? 22 : 20,
                fontWeight: 600,
                color: "#A7F3D0",
              }}
            >
              {data.testsLine}
            </div>
          ) : null}
        </>
      ) : (
        <div
          style={{
            fontFamily: "'Inter', sans-serif",
            fontSize: 28,
            fontWeight: 600,
            color: "#FDE68A",
          }}
        >
          Verified benchmark evidence unavailable — numeric claims omitted.
        </div>
      )}
    </div>
  );
};

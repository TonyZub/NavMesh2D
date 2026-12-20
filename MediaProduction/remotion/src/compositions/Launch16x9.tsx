import React from "react";
import { AbsoluteFill, Sequence } from "remotion";
import { CaptionTrack } from "../components/CaptionTrack";
import { DemoSequence } from "../components/DemoSequence";
import { SafeAreaDebug } from "../components/SafeAreaDebug";
import { LOCAL_FONT_FACES_CSS } from "../fonts";
import type { LaunchRenderProps } from "../launchTypes";

export const Launch16x9: React.FC<LaunchRenderProps> = (props) => {
  return (
    <AbsoluteFill style={{ backgroundColor: "#090E18", fontFamily: "'Inter', sans-serif" }}>
      <style>{LOCAL_FONT_FACES_CSS}</style>

      {props.segments.map((segment) => {
        const durationInFrames = Math.max(1, segment.endFrame - segment.startFrame);
        return (
          <Sequence
            key={segment.id}
            name={segment.id}
            from={segment.startFrame}
            durationInFrames={durationInFrames}
          >
            <DemoSequence
              segment={segment}
              benchmarkCard={props.benchmarkCard}
              outro={props.outro}
            />
          </Sequence>
        );
      })}

      <CaptionTrack captions={props.captions} />

      {props.showSafeAreaDebug ? <SafeAreaDebug /> : null}
    </AbsoluteFill>
  );
};

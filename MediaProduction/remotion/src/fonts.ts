import { staticFile } from "remotion";

/**
 * Local OFL font declarations (Inter + JetBrains Mono) bundled under remotion/public/fonts/.
 * Zero external CDN or Google Fonts requests during rendering.
 */
export const LOCAL_FONT_FACES_CSS = `
@font-face {
  font-family: 'Inter';
  font-style: normal;
  font-weight: 400;
  font-display: block;
  src: url('${staticFile("fonts/inter-latin-400-normal.woff2")}') format('woff2');
}
@font-face {
  font-family: 'Inter';
  font-style: normal;
  font-weight: 600;
  font-display: block;
  src: url('${staticFile("fonts/inter-latin-600-normal.woff2")}') format('woff2');
}
@font-face {
  font-family: 'Inter';
  font-style: normal;
  font-weight: 700;
  font-display: block;
  src: url('${staticFile("fonts/inter-latin-700-normal.woff2")}') format('woff2');
}
@font-face {
  font-family: 'JetBrains Mono';
  font-style: normal;
  font-weight: 400;
  font-display: block;
  src: url('${staticFile("fonts/jetbrains-mono-latin-400-normal.woff2")}') format('woff2');
}
@font-face {
  font-family: 'JetBrains Mono';
  font-style: normal;
  font-weight: 600;
  font-display: block;
  src: url('${staticFile("fonts/jetbrains-mono-latin-600-normal.woff2")}') format('woff2');
}
@font-face {
  font-family: 'JetBrains Mono';
  font-style: normal;
  font-weight: 700;
  font-display: block;
  src: url('${staticFile("fonts/jetbrains-mono-latin-700-normal.woff2")}') format('woff2');
}
`;

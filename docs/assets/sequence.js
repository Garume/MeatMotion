const sampleData = document.querySelector("#samples");
if (sampleData) {
  const english = document.documentElement.lang === "en";
  const samples = JSON.parse(sampleData.textContent);
  const actor = document.querySelector("#actor");
  const seek = document.querySelector("#seek");
  const play = document.querySelector("#play");
  const readout = document.querySelector("#readout");
  const lanes = document.querySelector("#lanes");
  const tag = document.querySelector("#tag");
  const values = ["#vx", "#va", "#vs"].map((id) => document.querySelector(id));
  const total = samples[samples.length - 1][0];
  let frame = 0;
  let startedAt = 0;

  function draw(index) {
    const [time, x, alpha, scale] = samples[index];
    actor.style.left = (100 * x) + "%";
    actor.style.opacity = alpha;
    actor.style.transform = "translate(-50%, -50%) scale(" + scale + ")";
    seek.value = index;
    seek.setAttribute("aria-valuetext", time.toFixed(2) + (english ? " seconds" : " 秒"));
    readout.textContent = time.toFixed(2) + " s";
    if (lanes) lanes.style.setProperty("--t", time / total);
    if (tag) tag.textContent = time.toFixed(2) + " s";
    // The guide's code moves local X from 0 to 5; the samples store it normalized.
    [x * 5, alpha, scale].forEach((value, i) => { if (values[i]) values[i].textContent = value.toFixed(2); });
  }

  function stop() {
    cancelAnimationFrame(frame);
    frame = 0;
    play.textContent = english ? "Play" : "再生";
  }

  function tick(now) {
    const last = samples.length - 1;
    const index = Math.min(last, Math.round((now - startedAt) / (samples[1][0] * 1000)));
    draw(index);
    if (index === last) stop();
    else frame = requestAnimationFrame(tick);
  }

  seek.max = samples.length - 1;
  seek.addEventListener("input", () => { stop(); draw(Number(seek.value)); });
  play.addEventListener("click", () => {
    if (frame) { stop(); return; }
    if (Number(seek.value) === samples.length - 1) draw(0);
    startedAt = performance.now() - samples[Number(seek.value)][0] * 1000;
    play.textContent = english ? "Pause" : "一時停止";
    frame = requestAnimationFrame(tick);
  });
  document.querySelector(".console").hidden = false;
  draw(Math.round((samples.length - 1) / 2));
}

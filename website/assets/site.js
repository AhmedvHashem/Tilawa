// Shared by the English and Arabic pages; all wording comes from the page.
const base = document.currentScript.src;
const arabic = document.documentElement.lang === "ar";
const digits = (s) => arabic ? s.replace(/\d/g, (d) => "٠١٢٣٤٥٦٧٨٩"[d]) : s;

// Screenshots: the page writes the macOS panel; the other platforms reuse its four views.
const tabs = [...document.querySelectorAll('[role="tab"]')];
const mac = document.getElementById("panel-macos");
for (const tab of tabs.slice(1)) {
  const os = tab.id.replace("tab-", "");
  const panel = mac.cloneNode(false);
  panel.id = `panel-${os}`;
  panel.setAttribute("aria-labelledby", tab.id);
  panel.hidden = true;
  panel.innerHTML = mac.innerHTML.replaceAll("macos-", `${os}-`).replaceAll(tabs[0].textContent, tab.textContent);
  mac.parentNode.append(panel);
}
const select = (tab) => {
  for (const t of tabs) {
    const on = t === tab;
    t.setAttribute("aria-selected", on);
    t.tabIndex = on ? 0 : -1;
    document.getElementById(t.getAttribute("aria-controls")).hidden = !on;
  }
  updateNav();
};
tabs.forEach((tab, i) => {
  tab.addEventListener("click", () => select(tab));
  tab.addEventListener("keydown", (e) => {
    const forward = { ArrowRight: 1, ArrowLeft: -1 }[e.key];
    if (!forward) return;
    const step = getComputedStyle(tab).direction === "rtl" ? -forward : forward;
    const next = tabs[(i + step + tabs.length) % tabs.length];
    select(next);
    next.focus();
  });
});

// Carousel: step the visible strip one screenshot at a time, in reading direction.
const steps = [...document.querySelectorAll("[data-step]")];
const visible = () => document.querySelector(".gallery:not([hidden])");
function updateNav() {
  const g = visible();
  const x = Math.abs(g.scrollLeft);
  steps[0].disabled = x < 4;
  steps[1].disabled = x + g.clientWidth >= g.scrollWidth - 4;
}
for (const b of steps) {
  b.addEventListener("click", () => {
    const g = visible();
    const width = g.firstElementChild.getBoundingClientRect().width + parseFloat(getComputedStyle(g).columnGap);
    const rtl = getComputedStyle(g).direction === "rtl";
    g.scrollBy({ left: Number(b.dataset.step) * width * (rtl ? -1 : 1) });
  });
}
for (const g of document.querySelectorAll(".gallery")) g.addEventListener("scroll", updateNav, { passive: true });
updateNav();

// Point the hero button at this visitor's platform.
const platform = (navigator.userAgentData?.platform || navigator.platform || navigator.userAgent).toLowerCase();
const mobile = /iphone|ipad|android/i.test(navigator.userAgent) || (navigator.maxTouchPoints > 1 && /mac/.test(platform));
const os = mobile ? null : /mac/.test(platform) ? "mac" : /win/.test(platform) ? "windows" : /linux/.test(platform) ? "linux" : null;
const heroLabel = document.getElementById("hero-label");
if (os) {
  heroLabel.textContent = heroLabel.dataset[os];
  document.querySelector(`[data-os="${os}"]`).classList.add("here");
}

// Fill in the latest release, published beside the pages by the update-feed workflow.
fetch(new URL("../latest.json", base), { cache: "no-cache" })
  .then((r) => r.ok ? r.json() : Promise.reject())
  .then((latest) => {
    const assets = latest.assets || {};
    for (const a of document.querySelectorAll("[data-asset]")) {
      if (assets[a.dataset.asset]) a.href = assets[a.dataset.asset];
    }
    for (const s of document.querySelectorAll("[data-file]")) {
      const url = assets[s.dataset.file];
      if (url) s.textContent = url.split("/").pop();
    }
    for (const v of document.querySelectorAll("[data-preview]")) {
      v.textContent = (latest.prerelease ? v.dataset.preview : v.dataset.stable).replace("{v}", digits(latest.version));
    }
    if (latest.releaseUrl) document.getElementById("release-notes").href = latest.releaseUrl;
    const mine = { mac: assets.macos, windows: assets.windowsSetup }[os];
    if (mine) document.getElementById("hero-download").href = mine;
  })
  .catch(() => {});

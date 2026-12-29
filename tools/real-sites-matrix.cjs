const fs = require("fs");
const os = require("os");
const path = require("path");
const { Builder } = require("selenium-webdriver");
const firefox = require("selenium-webdriver/firefox");

const bridgeRoot = path.join(
  process.env.USERPROFILE || os.homedir(),
  ".codex",
  "tools",
  "firefox-bridge",
);
const geckodriver = path.join(bridgeRoot, "vendor", "geckodriver.exe");
const firefoxBinary =
  process.env.FIREFOX_BINARY ||
  [
    "C:\\Program Files\\Mozilla Firefox\\firefox.exe",
    "C:\\Program Files (x86)\\Mozilla Firefox\\firefox.exe",
    path.join(process.env.LOCALAPPDATA || "", "Mozilla Firefox", "firefox.exe"),
  ].find((candidate) => candidate && fs.existsSync(candidate));

if (!firefoxBinary) throw new Error("Firefox not found");
if (!fs.existsSync(geckodriver)) throw new Error(`geckodriver not found: ${geckodriver}`);

const root = process.env.REAL_SITE_ROOT
  ? path.resolve(process.env.REAL_SITE_ROOT)
  : path.join(process.env.TEMP || os.tmpdir(), "longshot-real-sites");
const profile = fs.mkdtempSync(path.join(os.tmpdir(), "longshot-real-profile-"));

const sites = [
  { name: "sina-news", url: "https://news.sina.com.cn/", step: 640, maxFrames: 12 },
  { name: "thepaper", url: "https://www.thepaper.cn/", step: 640, maxFrames: 12 },
  { name: "xinhua", url: "https://www.news.cn/", step: 640, maxFrames: 12 },
  { name: "people", url: "http://www.people.com.cn/", step: 640, maxFrames: 12 },
  { name: "baidu-search", url: "https://www.baidu.com/s?wd=%E9%95%BF%E6%88%AA%E5%9B%BE", step: 640, maxFrames: 10 },
  { name: "cnblogs", url: "https://www.cnblogs.com/", step: 640, maxFrames: 12 },
  { name: "juejin", url: "https://juejin.cn/", step: 640, maxFrames: 12 },
  { name: "douban-movie", url: "https://movie.douban.com/", step: 640, maxFrames: 12 },
  { name: "autohome", url: "https://www.autohome.com.cn/", step: 640, maxFrames: 12 },
  { name: "hupu", url: "https://bbs.hupu.com/", step: 640, maxFrames: 12 },
  { name: "36kr", url: "https://36kr.com/", step: 640, maxFrames: 12 },
  { name: "jd-item", url: "https://item.jd.com/100012043978.html", step: 640, maxFrames: 12 },
  { name: "bilibili", url: "https://www.bilibili.com/", step: 640, maxFrames: 10 },
  { name: "qq-news", url: "https://news.qq.com/", step: 640, maxFrames: 10 },
  { name: "netease", url: "https://www.163.com/", step: 640, maxFrames: 10 },
  { name: "zhihu", url: "https://www.zhihu.com/question/19550225", step: 640, maxFrames: 10 },
  { name: "baike", url: "https://baike.baidu.com/item/%E9%95%BF%E6%88%AA%E5%9B%BE", step: 640, maxFrames: 10 },
  { name: "gov-cn", url: "https://www.gov.cn/", step: 640, maxFrames: 10 },
  { name: "chinanews", url: "https://www.chinanews.com.cn/", step: 640, maxFrames: 12 },
  { name: "ithome", url: "https://www.ithome.com/", step: 640, maxFrames: 12 },
  { name: "mydrivers", url: "https://www.mydrivers.com/", step: 640, maxFrames: 12 },
  { name: "eastmoney", url: "https://www.eastmoney.com/", step: 640, maxFrames: 12 },
  { name: "sspai", url: "https://sspai.com/", step: 640, maxFrames: 10 },
  { name: "icourse163", url: "https://www.icourse163.org/", step: 640, maxFrames: 10 },
  { name: "weibo-hot", url: "https://s.weibo.com/top/summary", step: 640, maxFrames: 8 },
  { name: "yiche", url: "https://www.yiche.com/", step: 640, maxFrames: 12 },
  { name: "dongchedi", url: "https://www.dongchedi.com/", step: 640, maxFrames: 10, startOffset: 760 },
  { name: "iqiyi", url: "https://www.iqiyi.com/", step: 640, maxFrames: 10, startOffset: 900 },
  { name: "youku", url: "https://www.youku.com/", step: 640, maxFrames: 10, startOffset: 900 },
  { name: "vqq", url: "https://v.qq.com/", step: 640, maxFrames: 10, startOffset: 900 },
  { name: "51job", url: "https://www.51job.com/", step: 640, maxFrames: 10, startOffset: 760 },
  { name: "suning", url: "https://www.suning.com/", step: 640, maxFrames: 10 },
  { name: "ctrip", url: "https://www.ctrip.com/", step: 640, maxFrames: 10 },
  { name: "cctv", url: "https://www.cctv.com/", step: 640, maxFrames: 10 },
];

const waitForPage = async (driver, settle) => {
  await driver.sleep(settle);
  await driver
    .executeAsyncScript(`
      const done = arguments[arguments.length - 1];
      const fonts = document.fonts && document.fonts.ready
        ? document.fonts.ready.catch(() => {})
        : Promise.resolve();
      const images = Array.from(document.images || []).filter((image) => !image.complete);
      const waitImage = (image) => new Promise((resolve) => {
        image.addEventListener("load", resolve, { once: true });
        image.addEventListener("error", resolve, { once: true });
        setTimeout(resolve, 1200);
      });
      Promise.race([
        Promise.all([fonts, ...images.map(waitImage)]),
        new Promise((resolve) => setTimeout(resolve, 2500)),
      ]).then(() => requestAnimationFrame(() => requestAnimationFrame(done)));
    `)
    .catch(() => {});
};

const findScrollerSource = `
  function findScroller() {
    const root = document.scrollingElement || document.documentElement;
    if (root && root.scrollHeight > innerHeight + 240) return root;
    let best = null;
    let bestArea = 0;
    for (const element of document.querySelectorAll("body *")) {
      if (element.scrollHeight <= element.clientHeight + 200) continue;
      const style = getComputedStyle(element);
      if (style.overflowY !== "auto" && style.overflowY !== "scroll") continue;
      const rect = element.getBoundingClientRect();
      if (rect.width < 200 || rect.height < 200) continue;
      const area = rect.width * rect.height;
      if (area > bestArea) {
        best = element;
        bestArea = area;
      }
    }
    return best || root;
  }
`;

const captureSite = async (driver, site, siteRoot) => {
  const step = Math.max(32, Number(process.env.REAL_SITE_STEP) || site.step || 640);
  const maxFrames = Math.max(2, Number(process.env.REAL_SITE_MAX_FRAMES) || site.maxFrames || 12);
  const settle = Math.max(80, Number(process.env.REAL_SITE_SETTLE) || site.settle || 620);
  const folder = path.join(siteRoot, "frames");
  fs.mkdirSync(folder, { recursive: true });
  const started = Date.now();
  let loaded = false;
  for (let attempt = 0; attempt < 2 && !loaded; attempt++) {
    try {
      await driver.get(site.url);
      loaded = true;
    } catch (error) {
      if (attempt === 1) throw error;
      await driver.sleep(1500);
    }
  }
  await waitForPage(driver, 2200);
  const startOffset = Math.max(0, Number(site.startOffset) || 0);
  if (startOffset > 0) {
    await driver.executeScript(`
      ${findScrollerSource}
      const scroller = findScroller();
      const target = Math.min(arguments[0], scroller.scrollHeight - scroller.clientHeight);
      if (scroller === (document.scrollingElement || document.documentElement)) {
        window.scrollTo(0, target);
      } else {
        scroller.scrollTop = target;
      }
    `, startOffset);
    await driver.sleep(700);
    await waitForPage(driver, 200);
  }

  const metadata = await driver.executeScript(`
    ${findScrollerSource}
    const scroller = findScroller();
    const fixed = Array.from(document.querySelectorAll("*")).filter((element) => {
      const style = getComputedStyle(element);
      const rect = element.getBoundingClientRect();
      return (style.position === "fixed" || style.position === "sticky")
        && rect.width > 40 && rect.height > 20;
    }).slice(0, 30).map((element) => ({
      tag: element.tagName,
      cls: String(element.className).slice(0, 80),
      pos: getComputedStyle(element).position,
      rect: element.getBoundingClientRect().toJSON(),
    }));
    return {
      url: location.href,
      title: document.title,
      viewport: { w: innerWidth, h: innerHeight, dpr: devicePixelRatio },
      scrollHeight: scroller.scrollHeight,
      scrollClientHeight: scroller.clientHeight,
      scrollerIsDocument: scroller === (document.scrollingElement || document.documentElement),
      fixed,
      readyState: document.readyState,
    };
  `);

  const frames = [];
  let previousActual = -1;
  for (let index = 0; index < maxFrames; index++) {
    const requested = startOffset + index * step;
    const scrollState = await driver.executeScript(`
      ${findScrollerSource}
      const scroller = findScroller();
      const target = Math.max(0, Math.min(arguments[0], scroller.scrollHeight - scroller.clientHeight));
      if (scroller === (document.scrollingElement || document.documentElement)) {
        window.scrollTo(0, target);
      } else {
        scroller.scrollTop = target;
      }
      return {
        requested: arguments[0],
        target,
        actual: scroller === (document.scrollingElement || document.documentElement) ? window.scrollY : scroller.scrollTop,
        scrollHeight: scroller.scrollHeight,
        clientHeight: scroller.clientHeight,
      };
    `, requested);
    await driver.sleep(settle);
    await waitForPage(driver, 120);

    const actualState = await driver.executeScript(`
      ${findScrollerSource}
      const scroller = findScroller();
      return {
        actual: scroller === (document.scrollingElement || document.documentElement) ? window.scrollY : scroller.scrollTop,
        scrollHeight: scroller.scrollHeight,
        clientHeight: scroller.clientHeight,
      };
    `);
    const base64 = await driver.takeScreenshot();
    const file = `scroll-${String(index).padStart(3, "0")}-${String(scrollState.actual).padStart(6, "0")}.png`;
    fs.writeFileSync(path.join(folder, file), Buffer.from(base64, "base64"));
    frames.push({
      file,
      index,
      requested,
      target: scrollState.target,
      actual: actualState.actual,
      scrollHeight: actualState.scrollHeight,
      clientHeight: actualState.clientHeight,
      atBottom: actualState.actual >= actualState.scrollHeight - actualState.clientHeight - 2,
    });
    console.log(`  ${site.name} frame ${index} requested=${requested} actual=${actualState.actual}`);

    if (actualState.actual <= previousActual + 1 && index > 0) break;
    if (actualState.actual >= actualState.scrollHeight - actualState.clientHeight - 2) break;
    previousActual = actualState.actual;
  }

  fs.writeFileSync(path.join(siteRoot, "meta.json"), JSON.stringify({
    site: site.name,
    url: metadata.url,
    title: metadata.title,
    viewport: metadata.viewport,
    scrollHeight: metadata.scrollHeight,
    scrollClientHeight: metadata.scrollClientHeight,
    scrollerIsDocument: metadata.scrollerIsDocument,
    fixed: metadata.fixed,
    step,
    maxFrames,
    settle,
    capturedAt: new Date().toISOString(),
    elapsedMs: Date.now() - started,
    frames,
  }, null, 2), "utf8");
  return frames.length;
};

(async () => {
  fs.mkdirSync(root, { recursive: true });
  const options = new firefox.Options();
  options.setBinary(firefoxBinary);
  options.addArguments("-headless", "-profile", profile, "-no-remote");
  options.setPreference("browser.aboutwelcome.enabled", false);
  options.setPreference("browser.shell.checkDefaultBrowser", false);
  options.setPreference("datareporting.policy.dataSubmissionEnabled", false);
  options.setPreference("toolkit.telemetry.enabled", false);
  options.setPreference("layout.css.scroll-behavior.smooth.enabled", false);
  options.setPreference("general.useragent.updates.enabled", false);

  const service = new firefox.ServiceBuilder(geckodriver);
  const driver = await new Builder()
    .forBrowser("firefox")
    .setFirefoxOptions(options)
    .setFirefoxService(service)
    .build();
  const results = [];
  try {
    await driver.manage().setTimeouts({ implicit: 1500, pageLoad: 60000, script: 30000 });
    await driver.manage().window().setRect({ width: 1366, height: 900, x: 0, y: 0 });
    const filter = String(process.env.REAL_SITE_FILTER || "").split(",").map((value) => value.trim()).filter(Boolean);
    const selected = filter.length === 0 ? sites : sites.filter((site) => filter.includes(site.name));
    for (const site of selected) {
      const siteRoot = path.join(root, site.name);
      fs.rmSync(siteRoot, { recursive: true, force: true });
      fs.mkdirSync(siteRoot, { recursive: true });
      console.log(`=== ${site.name} ${site.url}`);
      try {
        const count = await captureSite(driver, site, siteRoot);
        results.push({ site: site.name, ok: true, frames: count });
      } catch (error) {
        const message = String(error && error.stack || error);
        fs.writeFileSync(path.join(siteRoot, "error.txt"), message, "utf8");
        console.log(`  FAIL ${site.name}: ${String(error && error.message || error)}`);
        results.push({ site: site.name, ok: false, error: String(error && error.message || error) });
      }
    }
  } finally {
    await driver.quit().catch(() => {});
    fs.rmSync(profile, { recursive: true, force: true });
  }
  fs.writeFileSync(path.join(root, "summary.json"), JSON.stringify(results, null, 2), "utf8");
  console.log(`DONE ${root}`);
})().catch((error) => {
  console.error(error && error.stack || error);
  process.exitCode = 1;
});

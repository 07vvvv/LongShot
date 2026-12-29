const fs = require("node:fs");
const {firefox} = require(process.env.PLAYWRIGHT_CORE || "playwright-core");
const rows = Array.from({length:80}, (_,i) =>
   '<p style="font-size:'+(13+i%3)+'px"><b>'+(i+100)+'</b>  修订记录   '+((i*71+27)%149)+' 项</p>').join("");
const margin = process.argv.includes('--left') ? '0 0 0 20px' : process.argv.includes('--right') ? '0 20px 0 auto' : '0 auto';
const html = '<!doctype html><meta charset="utf-8"><style>'
  + '*{box-sizing:border-box} body{margin:0;color:#32465a;background:white;font:15px "Microsoft YaHei UI";}'
  + 'header,main,aside,nav,footer{position:absolute;overflow:hidden}header{top:0;left:0;right:0;height:69px;background:#234960;color:white;padding:22px;}'
  + 'footer{bottom:0;left:0;right:0;height:240px;background:#ecf0f4;padding:20px;}footer div{height:160px;padding:18px;background:white;color:#808080;}'
  + 'main,aside,nav{top:69px;bottom:240px;}aside,nav{padding:22px;color:white;line-height:44px;background:#4c6378;}'
  + 'aside{left:0;width:140px;}nav{right:0;width:102px;}main{left:140px;right:102px;overflow:auto;scrollbar-width:none;}'
  + 'p{height:37px;line-height:37px;width:166px;margin:' + margin + ';} b{color:#083287;}</style>'
  + '<header>版本管理  /  本地草稿</header><main>'+rows+'</main><aside>项目总览<br>成员<br>共享空间<br>归档<br>设置</aside><nav>作者<br>审核<br>发布</nav><footer><div>添加评论…</div>仅保存在本地</footer>';

const steps = [0, 7, 8, 9, 4, 10, 8, 7, 9, 8, 8, 7, 8, 9, 7, 8, 64, 64, 64,
               -8, -64, -64, -64, -64, -64, -64, -32, 64, 64];

async function collect(browser, width, height) {
  const dir = 'frames-' + width;
  fs.mkdirSync(dir, {recursive: true});
  const page = await browser.newPage({
    viewport: {width, height}, offline: true, deviceScaleFactor: 1
  });
  await page.setContent(html);
  await page.evaluate(() => document.fonts.ready);
  async function capture(y, filename) {
    const actual = await page.evaluate(async target => {
      const main = document.querySelector('main');
      main.scrollTop = target;
      await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
      return main.scrollTop;
    }, y);
    if (actual !== y) throw Error('Expected scrollTop=' + y + ', got ' + actual);
    await page.screenshot({path: dir + '/' + filename + '.png'});
  }

  const start = 480;
  let pos = start;
  const offsets = [];
  for (const step of steps) {
    pos += step;
    await capture(pos, offsets.length);
    offsets.push(pos - start);
  }
  fs.writeFileSync(dir + '/positions.txt', offsets.join('\n'));
  // Render the entire traversed range as one independent reference frame.
  const lo = Math.min(...offsets), hi = Math.max(...offsets);
  await page.setViewportSize({width, height: height + hi - lo});
  await capture(start + lo, 'expected');
  console.log(width, height, lo, hi, offsets.length);
  await page.close();
}

(async () => {
  const browser = await firefox.launch({headless: true});
  try {
    console.log("Firefox", browser.version());
    fs.writeFileSync("fixture.html", html);
    await collect(browser, 1182, 562);
    await collect(browser, 1383, 630);
  } finally {
    await browser.close();
  }
})().catch(error => {
  console.error(error);
  process.exitCode = 1;
});

const fs = require("node:fs");
const {firefox} = require(process.env.PLAYWRIGHT_CORE || "playwright-core");
const rows = Array.from({length:16}, (_,i) => `
  <section>
    <div class="bubble">第 ${i+1} 次评审。能标记下重复行吗？</div>
    <h3>第 ${100+i} 版 · 合并记录</h3>
    <p>已逐项核对清单，以下是本次修改范围。</p>
    <pre>function inspect${i}(rows) {<br>  const seed = ${17*i+3};<br>  return rows.map(x =&gt; x + seed);<br>}</pre>
    <p>记录编号：${10437*i+271}</p>
    <p class="small">已保存草稿 · ${17+i} 分钟前</p>
  </section>
`).join("");
const html = `<!doctype html><meta charset="utf-8"><style>
*{box-sizing:border-box}
body{margin:0;color:#202327;background:white;font:15px "Microsoft YaHei UI";}
header,main,aside,nav{position:absolute;overflow:hidden}
header{top:0;left:252px;right:0;height:70px;background:white;padding:22px;border-bottom:1px solid #dbdde1;}
header span{float:right;color:#666;font-size:13px;}
aside{top:0;bottom:0;left:0;width:252px;padding:24px;color:#30363b;line-height:46px;background:#f4f5f7;border-right:1px solid #dedfe0;}
main{top:70px;bottom:0;left:252px;right:12px;overflow:auto;scrollbar-width:none;}
nav{top:70px;bottom:0;right:0;width:12px;background:#f6f6f6;}
nav div{position:absolute;border-radius:4px;left:2px;width:8px;background:#a6a6a6;height:95px;}
section{position:relative;margin-left:195px;width:604px;height:433px;padding-top:14px;}
.bubble{margin-left:auto;width:280px;line-height:45px;height:45px;padding:0 18px;background:#eff0f4;}
h3{font-size:17px;line-height:26px;margin:19px 0 7px;}
p{margin:10px 0;line-height:25px;}
pre{margin:17px 0;background:#f6f7f9;padding:15px;line-height:24px;font-family:Consolas,monospace;}
.small{font-size:13px;color:#777;}
</style>
<header>当前会话　 · 　版本记录 <span>同步中 <b id="time"></b>　　分享</span></header>
<aside>本地工作区<br>＋ 新建对话<br>搜索记录<br>项目文件<br><br>最近打开<br>长截图问题<br>文档同步<br>设计讨论<br>整理收件箱<br>测试清单<br>收藏</aside>
<main>${rows}</main><nav><div></div></nav>`;
const steps = [0,4,28,31,47,99,64,67,62,41,30,19,9,1,7,8,22,23,106,51,83,146];
(async () => {
  const browser = await firefox.launch({headless:true});
  try {
    const width=1144,height=674;
    const page=await browser.newPage({viewport:{width,height},offline:true,deviceScaleFactor:1});
    const dir='frames';
    fs.mkdirSync(dir,{recursive:true});
    fs.writeFileSync('fixture.html',html);
    await page.setContent(html);
    await page.evaluate(()=>document.fonts.ready);
    const start=46, offsets=[];
    let pos=start;
    async function capture(y,filename,idx){
      const actual=await page.evaluate(async ([target,idx])=>{
        const main=document.querySelector('main');
        main.scrollTop=target;
        document.querySelector('#time').textContent=String(100+idx);
        document.querySelector('nav div').style.top=Math.round(509*target/(main.scrollHeight-604))+'px';
        await new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)));
        return main.scrollTop;
      }, [y,idx]);
      if(actual!==y) throw Error("Offset mismatch");
      await page.screenshot({path:dir+'/'+filename+'.png'});
    }
    for(const step of steps){
      pos+=step;
      await capture(pos,offsets.length,offsets.length);
      offsets.push(pos-start);
    }
    fs.writeFileSync(dir+'/positions.txt',offsets.join('\n'));
    await page.setViewportSize({width,height:height+pos-start});
    await capture(start,"expected",0);
    console.log(browser.version(),width,height,pos-start,offsets.length);
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});

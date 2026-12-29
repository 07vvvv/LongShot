const {firefox}=require(process.env.PLAYWRIGHT_CORE||"playwright-core");
const readline=require("node:readline").createInterface({input:process.stdin});
const replies=readline[Symbol.asyncIterator]();
async function command(text) {
  console.log(text);
  const result=await replies.next();
  if(result.done || result.value!=="OK") throw Error("capture failed: "+text);
}
const sleep=n=>new Promise(resolve=>setTimeout(resolve,n));
(async()=>{
  const browser=await firefox.launch({headless:false,firefoxUserPrefs:{
    "general.smoothScroll":false,"mousewheel.default.delta_multiplier_y":100
  }});
  try {
    const width=process.env.LONGSHOT_WIDE_TEST==="1"?960:740;
    const side=(width-520)/2;
    const page=await browser.newPage({viewport:{width,height:588},offline:true,deviceScaleFactor:1});
    const title="LongShotCheck"+process.pid;
    const body=Array.from({length:100},(_,i)=>'<section><b>'+ (i+1) +' · 修改记录</b><p>核对文字和固定区域，条目 '+(1457*i+1352)+'。</p><pre>const result = sample('+ (i*1723+72)+');</pre></section>').join("");
    await page.setContent('<!doctype html><meta charset=utf-8><title>'+title+'</title><style>'+
      '*{box-sizing:border-box}body{margin:0;font:15px/24px "Microsoft YaHei";color:#202733;background:#fff}header,aside,footer,main,nav{position:absolute;overflow:hidden}aside,nav{width:110px;top:0;bottom:0;background:#f6f7fa;padding:22px}aside{left:0;border-right:1px solid #dadde0}aside:before{content:"";position:absolute;left:76px;top:0;bottom:0;border-right:1px solid #ced6df}nav{right:0;border-left:1px solid #d5dce3}header,footer{left:110px;width:520px;padding:20px}header{height:68px;border-bottom:1px solid #dadde0}footer{top:468px;height:120px;background:#fbfcfd;border-top:1px solid #dce1e9}main{left:110px;top:68px;height:400px;width:520px;overflow:auto;scrollbar-width:none}section{padding:13px 24px;height:154px}p{margin:6px 0}pre{padding:9px;background:#f3f5f7;margin:8px 0;font:14px/20px Consolas}#counter{float:right}#rail{display:none;position:absolute;left:630px;top:68px;width:12px;height:400px;background:#e9ebef}#thumb{position:absolute;left:2px;width:8px;height:78px;background:#aaa;border-radius:4px}</style>'+
      '<aside>工作区<br><br>最近　　项目记录<br>文件　　截图工具<br>设置　　文档</aside><nav>章节列表<br><br>一、检查内容<br><br>二、测试滚动<br><br>三、核对结果</nav><header>长截图验证 <span id=counter>0</span></header><main>'+body+'</main><footer>在此输入消息</footer><div id=rail><div id=thumb></div></div>');
    if(width===960)await page.addStyleTag({content:`aside,nav{width:${side}px}header,footer,main{left:${side}px}#rail{left:${side+520}px}`});
    await page.bringToFront();
    await page.evaluate(async()=>{await document.fonts.ready;window.scroller=document.querySelector('main');
      window.change=()=>{if(window.dynamic){counter.textContent=String(scroller.scrollTop);thumb.style.top=Math.floor(scroller.scrollTop/18)+"px"}};
      scroller.addEventListener('scroll',change)});
    await sleep(380);
    const geo=await page.evaluate(()=>[mozInnerScreenX,mozInnerScreenY,devicePixelRatio]);
    if(geo[2]!==1)throw Error("Need OS scale 100%: "+geo);
    await command("window "+title+" "+geo.slice(0,2).join(" ")+" "+browser.version());
    async function move(y){await page.evaluate(y=>{scroller.scrollTop=y;change()},y);await sleep(85)}
    if(process.env.LONGSHOT_COMPACT==="1"){
      // The selected corner includes the sidebar and two floating bottom panels.
      await page.addStyleTag({content:`
        aside{width:257px;height:350px}main{left:257px;top:0;width:350px;height:350px;white-space:nowrap;font:14px/23px "Microsoft YaHei UI";padding-left:24px}
        header,nav,footer,#rail{display:none}
        #inputs{display:none;position:absolute;left:257px;top:155px;width:350px;height:139px;background:white}
        #inputs:before,#inputs:after{position:absolute;content:"问题　　请补充一条信息";top:3px;left:17px;width:360px;border:1px solid #ededed;border-radius:16px;padding:16px;height:100px}
        #inputs:after{top:146px;content:"＋　一起工作";background:white;box-shadow:0 0 8px #0001;height:40px;padding:10px}
        #badge{position:absolute;display:none;left:574px;top:116px;height:37px;width:65px;border:1px solid #eee;border-radius:15px;background:white;color:#8653d5;text-align:center;line-height:35px}
      `});
      await page.evaluate(()=>{
        scroller.innerHTML=Array.from({length:200},(_,i)=>'<div>第 '+(i+1)+' 项　记录 '+(i*7123+785)+'　核对文字与固定区域</div>').join("");
        document.body.insertAdjacentHTML("beforeend",'<div id=inputs></div><div id=badge>记录</div>');
      });
      for(let y=0;y<3300;y+=155){await move(y);await command("ref "+y)}
      await page.evaluate(()=>{inputs.style.display=badge.style.display="block"});
      await page.mouse.move(400,80);
      const up=[-4,-28,-31,-47,-77,-62,-41,-30,-9,-1,-52,-81];
      const paths=[
        ["compactWheel",Array(10).fill(-72),74,true],
        ["compactUp",up,42],
        ["compactFast",Array(10).fill(-101),34],
        ["compactReverse",[...up,...Array(10).fill(68),-52,-31,-72,-65,-46],55],
        ["compactReturn",[...Array(9).fill(-76),610,96,54,70],61],
        ["compactDown",Array(12).fill(69),55],
        ["compactSkip",[-244],88],
        ["compactRecover",[-69,-76,-231,130,-82,-76],90]
      ];
      for(const [name,steps,delay,wheel] of paths){
        await move(1600);
        await command("start "+name);
        let lo=1600,hi=1600,pos=1600;
        for(const step of steps){
          console.log("wheel "+step);
          if(wheel)await page.mouse.wheel(0,step);
          else await page.evaluate(d=>scroller.scrollBy(0,d),step);
          await sleep(delay);
          pos=await page.evaluate(()=>scroller.scrollTop);
          if(pos>hi)await command("peak");
          lo=Math.min(lo,pos);hi=Math.max(hi,pos);
        }
        await sleep(100);
        pos=await page.evaluate(()=>scroller.scrollTop);
        await command("finish "+Math.min(lo,pos)+" "+Math.max(hi,pos)+" "+pos);
      }
      return;
    }
    for(let i=0;i<10;i++){await move(i*400);await command("ref "+(i*400))}
    await page.mouse.move(455,220);
    const seq=[-112,-112,-112,-112,-112,-112,100,100,100,100,100,100,100,100,100,100,100,100,-86,-86,-86,-86,-86,136,136,136,136,136];
    const cases=[
      ["wheel",Array(12).fill(104),68,false,true],
      ["fast",Array(16).fill(106),34,false,false],
      ["back",seq,45,false,false],
      ["panels",seq,48,true,false],
      ["fastUp",Array(12).fill(-112),32,true,false],
      ["wheelBack",seq,58,true,true]
    ];
    const jumps=[
      ["returnDown",[...Array(10).fill(104),-720,...Array(9).fill(100)],62,true,false],
      ["returnUp",[...Array(10).fill(-104),720,...Array(9).fill(-100)],62,false,false],
      ["jumpAcross",[...Array(7).fill(104),-848,-92,-97,-104],70,true,false],
      ["gap",[...Array(6).fill(104),492],80,true,false],
      ["gapUp",[...Array(6).fill(-104),-492],80,false,false],
      ["firstSkip",[492],100,true,false],
      ["firstSkipUp",[-492],100,false,false],
      ["recover",[104,104,104,104,492,-250,250,104],90,true,false]
    ];
    const uiTests=[
      ["flat",seq,55,false,false],
      ["flatUp",Array(9).fill(-112),48,true,false],
      ["hover",seq,55,true,true],
      ["hoverUp",Array(9).fill(-112),42,false,false],
      ["tint",seq,55,false,false],
      ["tintJump",jumps[0][1],66,true,false],
      ["mixed",seq,54,true,false],
      ["mixedSkip",[492],90,true,false]
    ];
    const ui=process.env.LONGSHOT_UI_TEST==="1";
    const tests=ui?uiTests:process.env.LONGSHOT_JUMPS==="1"?jumps:cases;
    if(ui)await page.addStyleTag({content:`
      .flat header,.flat footer,.mixed header,.mixed footer{background:#fff;border:none}
      .flat footer:before,.mixed footer:before{content:"";position:absolute;inset:10px;border:1px solid #e9ebef;border-radius:18px;box-shadow:0 0 7px #0000000a}
      section{position:relative}
      .hover section:hover:after,.mixed section:hover:after{content:"复制";position:absolute;top:12px;right:30px;width:42px;text-align:center;color:#626977;background:#e9ecf1;border-radius:4px}
      .tint section:hover,.mixed section:hover{background:#f6f8fa}
    `});
    // Use one browser for the body-only run and the full-window recovery check.
    if(process.env.LONGSHOT_CHECK_RECOVERY==="1")tests.push(["recoverPanel",jumps[7][1],90,true,false]);
    for(const [name,steps,delay,dynamic,wheel] of tests){
      if(process.env.LONGSHOT_CASE && name!==process.env.LONGSHOT_CASE)continue;
      if(ui)await page.evaluate(n=>{document.body.className=n.replace(/Up|Jump|Skip/,"")},name);
      await page.evaluate(d=>{window.dynamic=d;rail.style.display=d?"block":"none"},dynamic);
      await move(1600);
      await command("start "+name);
      let min=1600,max=1600,y=1600;
      for(const step of steps){
        console.log("wheel "+step);
        if(wheel)await page.mouse.wheel(0,step);
        else await page.evaluate(d=>scroller.scrollBy(0,d),step);
        await sleep(delay);
        y=await page.evaluate(()=>scroller.scrollTop);
        min=Math.min(min,y);max=Math.max(max,y);
      }
      await sleep(95);
      y=await page.evaluate(()=>scroller.scrollTop);
      await command("finish "+Math.min(min,y)+" "+Math.max(max,y)+" "+y);
    }
  }finally{await browser.close();readline.close()}
})().catch(e=>{console.error(e);process.exitCode=1;readline.close()});

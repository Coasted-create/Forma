// Optional offline check after ./Build.ps1 -Screens. Requires playwright-core and installed Edge or Chrome.
const { chromium } = require('playwright-core');
const { pathToFileURL } = require('node:url');
const path = require('node:path');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const filename=path.resolve(__dirname,'../artifacts/Forma-Vorschau.html');
const executablePath = [process.env.EDGE_PATH, process.env['ProgramFiles(x86)']+'\\Microsoft\\Edge\\Application\\msedge.exe', process.env.ProgramFiles+'\\Google\\Chrome\\Application\\chrome.exe'].find(s=>s && fs.existsSync(s));
(async()=>{
 const browser=await chromium.launch({executablePath,headless:true,args:['--disable-background-networking']});
 try {
  const page=await browser.newPage({viewport:{width:1440,height:910},offline:true});
  const errors=[];
  page.on('pageerror',e=>errors.push(String(e)));
  await page.goto(pathToFileURL(filename).href);
  await page.locator('#tools button').first().waitFor({timeout:4000});
  assert.equal(await page.locator('nav button').count(),27);
  const number=await page.evaluate(async()=>{
    const names=new Set();
    const screen=document.getElementById('screen');
    const select=(key,value)=>{
      const input=document.getElementById(key);
      input.value=value;
      input.dispatchEvent(new Event('change'));
    };
    for(const [i,button] of [...document.querySelectorAll('nav button')].entries()){
      button.click();
      for(const lang of i<2 ? ['de'] : ['en','de']){
        for(const size of i<2 ? ['550'] : ['460','550','720']){
          if(i>=2){ select('lang',lang); select('size',size); }
          await screen.decode();
          if(!screen.alt.includes(lang+' · '+size+' px') || !screen.naturalWidth || !screen.naturalHeight ||
              button.getAttribute('aria-pressed')!=='true') throw new Error(screen.alt);
          names.add(screen.alt);
        }
      }
    }
    return names.size;
  });
  assert.equal(number,152);
  for(const size of [{width:1440,height:810},{width:390,height:844}]){
    await page.setViewportSize(size);
    for(let i=1;i<=6;++i){
      await page.keyboard.press(String(i));
      assert.equal(await page.locator('#tools button').nth(i-1).getAttribute('aria-pressed'),'true');
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth <= innerWidth+1));
    }
  }
  assert.deepEqual(errors,[]);
  console.log('PASS 152 offline Forma report frames and mode shortcuts at desktop and mobile widths');
 } finally {await browser.close();}
})().catch(err=>{console.error(err);process.exitCode=1;});

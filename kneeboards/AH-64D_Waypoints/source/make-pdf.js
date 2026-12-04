const { chromium } = require('playwright');
(async()=>{const b=await chromium.launch();const p=await b.newPage();
await p.goto('file://'+process.argv[2]);await p.pdf({path:process.argv[3],width:'7.5in',height:'10in',printBackground:true,margin:{top:'0.35in',bottom:'0.4in',left:'0.4in',right:'0.4in'}});await b.close();})();

const fs=require('fs');
const signalr=require('D:/Personal/Project_tut/NiftyLightGBM_App/app/frontend/node_modules/@microsoft/signalr');
const plans=JSON.parse(fs.readFileSync('D:/Personal/Project_tut/NiftyLightGBM_App/models/bel_v3_experiments/SEL-R02-01/plans.json','utf8'));
const output='D:/Project/nifty/nifty/output/Dec31_Urgent_Recovery/signalr-1305.json';
const connection=new signalr.HubConnectionBuilder().withUrl('http://127.0.0.1:5193/hubs/market').configureLogging(signalr.LogLevel.None).build();
const received=new Map(),acks=[];let finish;
const done=new Promise(resolve=>finish=resolve);let invalid=0,minuteEvents=0;
connection.on('BelV3MinuteResearchDecision',()=>minuteEvents++);
connection.on('BelV3ResearchDecision',async row=>{
  const p=plans[row?.score?.target];
  if(!p||row.source!=='LIVE_OBSERVATION'||row.modelVersion!=='SEL-R02-01'||row.decision!=='NO_TRADE'||row.score.qualified!==false||
    row.score.modelHash!==p.model.sha256||row.score.horizon!==p.horizon||row.score.release!=='cfb4d4a60e9d4ffb346a3c62f4c1fc906003fc10eff40538b1d367e18b43d59a') {invalid++;return;}
  received.set(row.score.target,{...row,ClientReceivedUtc:new Date().toISOString()});
  acks.push(connection.invoke('AcknowledgeBelV3',row.signalId));
  if(received.size===5){await Promise.all(acks);finish(true);}
});
(async()=>{
  let timeout;
  try{
    await connection.start();await connection.invoke('SubscribeBel');
    timeout=setTimeout(()=>finish(false),65000);
    const complete=await done;
    fs.writeFileSync(output,JSON.stringify({CapturedUtc:new Date().toISOString(),CompleteFivePlanBatch:complete,InvalidPayloads:invalid,
      Frames:[...received.values()],MinuteEvents:minuteEvents,MinuteObserverLoaded:false,Scope:'LIVE_TRANSPORT_NOT_SUCCESSFUL_INFERENCE',ResearchOnly:true,Decision:'NO_TRADE'},null,2));
    console.log(JSON.stringify({FivePlanFrames:received.size,InvalidPayloads:invalid,Statuses:[...received.values()].map(r=>r.score.status),MinuteEvents:minuteEvents}));
    if(!complete||invalid)process.exitCode=1;
  }finally{clearTimeout(timeout);await connection.stop();}
})().catch(error=>{console.error(error.name);process.exitCode=1;});

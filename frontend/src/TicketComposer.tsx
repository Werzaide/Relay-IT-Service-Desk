import {useEffect,useRef,useState} from 'react';
import {Sparkles,RefreshCw,CheckCircle2,AlertTriangle,ArrowRight} from 'lucide-react';
import {api,categories,priorities,message} from './api';

const templates=[
 {name:'VPN connectivity',title:'VPN connection issue',description:'Describe the VPN client, error message, network and when the issue started.',category:'Network',priority:'Medium'},
 {name:'Account access',title:'Unable to access account',description:'Describe the affected service and error message. Do not include passwords or MFA codes.',category:'Access',priority:'Medium'},
 {name:'Hardware fault',title:'Equipment malfunction',description:'Describe the device, asset tag, symptoms and affected work.',category:'Hardware',priority:'Medium'},
 {name:'Software problem',title:'Application error',description:'Describe the application, version, error message and steps to reproduce.',category:'Software',priority:'Medium'}
];
type Suggestion={category:string;priority:string;suggestion:string;source:string};
export function TicketComposer({created}:{created:(id:number)=>void}){
 const [template,setTemplate]=useState('');
 const [title,setTitle]=useState(''),[description,setDescription]=useState(''),[category,setCategory]=useState('Software'),[priority,setPriority]=useState('Medium');
 const [suggestion,setSuggestion]=useState<Suggestion|null>(null),[aiError,setAiError]=useState(''),[phase,setPhase]=useState<'idle'|'waiting'|'loading'|'ready'|'error'>('idle'),[retry,setRetry]=useState(0),[saving,setSaving]=useState(false),[error,setError]=useState('');
 const cache=useRef(new Map<string,Suggestion>());
 const valid=title.trim().length>=4&&description.trim().length>=10;
 const draftKey=JSON.stringify([title.trim(),description.trim()]);
 useEffect(()=>{
   setSuggestion(null);setAiError('');
   if(!valid){setPhase('idle');return}
   const cached=cache.current.get(draftKey);
   if(cached){setSuggestion(cached);setPhase('ready');return}
   const controller=new AbortController();let active=true;
   setPhase('waiting');
   const timer=window.setTimeout(async()=>{
     setPhase('loading');
     try{
       const r=await api<Suggestion>('/assistant','POST',{title:title.trim(),description:description.trim()},controller.signal);
       if(!active)return;
       if(!r.source.startsWith('OpenRouter')||!r.suggestion.trim())throw new Error('No AI-generated answer was returned.');
       cache.current.set(draftKey,r);setSuggestion(r);setPhase('ready');
     }catch(e){if(active&&!controller.signal.aborted){setAiError(message(e));setPhase('error')}}
   },2500);
   return()=>{active=false;clearTimeout(timer);controller.abort()}
 },[draftKey,valid,retry]);
 const classificationAvailable=!!suggestion&&(categories.includes(suggestion.category)||priorities.includes(suggestion.priority));
 return <form className="form ticket-composer" onSubmit={async e=>{
   e.preventDefault();if(saving)return;setSaving(true);setError('');
   try{const r=await api<{id:number}>('/tickets','POST',{title,description,category,priority});created(r.id)}catch(e){setError(message(e))}finally{setSaving(false)}
 }}>
   <p className="muted">Live AI sends the subject and description to OpenRouter automatically. Use fictional, non-sensitive data only; never enter credentials or confidential information.</p>
   <label>Ticket template<select value={template} onChange={e=>{setTemplate(e.target.value);const t=templates.find(t=>t.name===e.target.value);if(t){setTitle(t.title);setDescription(t.description);setCategory(t.category);setPriority(t.priority)}}}><option value="">Start from scratch</option>{templates.map(t=><option key={t.name}>{t.name}</option>)}</select></label>
   <label>Subject<input value={title} onChange={e=>setTitle(e.target.value)} minLength={4} maxLength={120} required placeholder="e.g. DNS lookup fails"/></label>
   <label>Description<textarea value={description} onChange={e=>setDescription(e.target.value)} rows={5} minLength={10} maxLength={4000} required placeholder="Describe the issue, errors and affected devices…"/></label>
   <section className="inline-ai" aria-label="AI suggestions">
    <div className="inline-ai-heading"><span className="metric-icon violet"><Sparkles size={20}/></span><div><h3>AI troubleshooting</h3><p className="muted">OpenRouter · Free cloud AI</p></div><span className="chip">Live suggestions</span></div>
    <p className="muted">AI-generated troubleshooting tailored to your request.</p>
    <div aria-live="polite" className="inline-ai-answer">
      {!valid?<p className="muted">Add a subject and at least 10 characters of description to start.</p>:phase==='waiting'?<p className="muted">Waiting for you to finish typing…</p>:phase==='loading'?<p className="ai-loading"><RefreshCw size={16}/> Asking OpenRouter…</p>:phase==='error'?<div className="ai-error"><AlertTriangle size={18}/><div><strong>AI unavailable</strong><p>{aiError}</p><button type="button" className="secondary" onClick={()=>setRetry(r=>r+1)}>Retry AI</button></div></div>:suggestion?<><div className="ai-source"><CheckCircle2 size={16}/><span>{suggestion.source}</span></div><p className="article-text">{suggestion.suggestion}</p>{classificationAvailable&&<div className="ai-classification"><span>{suggestion.category||'No category'} · {suggestion.priority||'No priority'}</span><button type="button" className="secondary" onClick={()=>{if(categories.includes(suggestion.category))setCategory(suggestion.category);if(priorities.includes(suggestion.priority))setPriority(suggestion.priority)}}>Apply suggestions</button></div>}<p className="muted">Review AI advice before following it.</p></>:null}
    </div>
   </section>
   <div className="two"><label>Category<select value={category} onChange={e=>setCategory(e.target.value)}>{categories.map(c=><option key={c}>{c}</option>)}</select></label><label>Priority<select value={priority} onChange={e=>setPriority(e.target.value)}>{priorities.map(p=><option key={p}>{p}</option>)}</select></label></div>
   {error&&<p className="error" role="alert">{error}</p>}
   <button className="primary" disabled={saving}>{saving?'Creating…':'Create ticket'}<ArrowRight size={16}/></button>
 </form>
}

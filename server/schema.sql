begin;
select pg_advisory_xact_lock(833331);
create table if not exists users(
 id text primary key, login text unique not null, name text not null, hash text not null, dept text not null default '', groups text not null default '',
 role text not null default 'member', active boolean not null default true, deleted boolean not null default false,
 reader boolean not null default false, cloud boolean not null default false, reset boolean not null default true);
create table if not exists sessions(token text primary key, uid text references users, expires timestamptz not null);
create table if not exists meetings(
 id text primary key, owner text references users not null, title text not null, started timestamp not null, people text not null, notes text not null, transcript text not null,
 summary text not null default '', analysis text not null default '', bytes bigint not null, seconds int not null, mode text not null, category text not null,
 rev int not null default 1, mutation text not null, private boolean not null default false, archived boolean not null default false,
 shared text not null default '', updated timestamptz not null default now());
create index if not exists by_owner on meetings(owner,started desc);
create index if not exists by_start on meetings(started desc);
create table if not exists models(kind text primary key,url text not null,model text not null,secret text not null);
create table if not exists policy(id int primary key, audio text default 'text', auto boolean default false, ai boolean default false, offline boolean default true);
insert into policy(id) values(1) on conflict do nothing;
create table if not exists templates(name text primary key,prompt text not null);
insert into templates values('通用会议','总结主题、关键讨论、决议、未解决的问题和明确提出的后续事项。'),('部门周会','梳理进度、阻碍、讨论结果和下周安排。'),('项目评审','按项目目标、方案比较、取舍依据、结论和风险整理。') on conflict do nothing;
create table if not exists jobs(id text primary key,mid text,uid text not null,rev int not null,kind text not null,state text not null default 'queued',details text not null default '',result text not null default '',err text not null default '',attempt int default 0,available timestamptz default now(),created timestamptz default now());
create unique index if not exists inflight on jobs(mid,kind,rev) where state in ('queued','running');
create index if not exists ready on jobs(available) where state in ('queued','running');
create table if not exists audit(at timestamptz default now(),actor text,action text,target text);
create table if not exists failed(login text,at timestamptz default now());
create index if not exists failure_time on failed(at);
commit;

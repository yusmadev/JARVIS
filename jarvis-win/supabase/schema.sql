-- Profil du compte Jarvis.
-- À exécuter une fois dans Supabase → SQL Editor, avant de distribuer
-- l'application. Chaque ligne appartient à un compte, et les politiques
-- ci-dessous empêchent de lire ou d'écrire celle d'un autre.

create table if not exists public.profiles (
    id uuid primary key references auth.users (id) on delete cascade,
    first_name text not null default '',
    class_name text not null default '',
    tone text not null default 'frere',
    theme text not null default 'craie',
    updated_at timestamptz not null default now()
);

alter table public.profiles enable row level security;

drop policy if exists "profil : lecture du sien" on public.profiles;
create policy "profil : lecture du sien"
    on public.profiles for select
    using (auth.uid() = id);

drop policy if exists "profil : création du sien" on public.profiles;
create policy "profil : création du sien"
    on public.profiles for insert
    with check (auth.uid() = id);

drop policy if exists "profil : mise à jour du sien" on public.profiles;
create policy "profil : mise à jour du sien"
    on public.profiles for update
    using (auth.uid() = id)
    with check (auth.uid() = id);

-- CopyThemAll: copy every URL in the selection, or in the whole page, one per line.

local ENTITIES = {
  ["&amp;"] = "&",
  ["&lt;"] = "<",
  ["&gt;"] = ">",
  ["&quot;"] = '"',
  ["&apos;"] = "'",
  ["&#39;"] = "'",
  ["&#x27;"] = "'",
  ["&nbsp;"] = " "
}

local function trim(s)
  return (s:gsub("^%s+", ""):gsub("%s+$", ""))
end

local function decode_entities(s)
  for _ = 1, 3 do
    local changed = false
    s = s:gsub("&([%w#]+);?", function(code)
      code = code:gsub(";$", "")
      local key = "&" .. code .. ";"
      local plain = ENTITIES[key]
      if plain then
        changed = true
        return plain
      end
      local dec = code:match("^#(%d+)$")
      local hex = code:match("^#x(%x+)$")
      local n = dec and tonumber(dec) or (hex and tonumber(hex, 16))
      if n and n >= 32 and n <= 126 then
        changed = true
        return string.char(n)
      end
      return nil
    end)
    if not changed then break end
  end
  return s
end

local function clean_url(raw)
  local s = decode_entities(raw)
  s = s:gsub("[%s,.;:!?%)%]%}%<%>\"']+$", "")
  s = s:gsub("&[a-zA-Z0-9#]+;?$", "")
  s = s:gsub("[%s,.;:!?%)%]%}%<%>\"']+$", "")
  s = trim(s)
  if s:sub(1, 4):lower() == "www." then
    s = "https://" .. s
  end
  local lower = s:lower()
  if not (lower:match("^https?://%S") or lower:match("^ftp://%S")) then
    return nil
  end
  return s
end

local function boundary_ok(s, start)
  if start <= 1 then return true end
  return not s:sub(start - 1, start - 1):match("[%w%._-]")
end

local function find_next(s, pos)
  local lower = s:lower()
  local from = pos
  while from <= #s do
    local a = lower:find("https?://", from)
    local b = lower:find("ftp://", from, true)
    local c = lower:find("www.", from, true)
    local best
    if a and (not best or a < best) then best = a end
    if b and (not best or b < best) then best = b end
    if c and (not best or c < best) then best = c end
    if not best then return nil end
    if boundary_ok(s, best) then return best end
    from = best + 1
  end
  return nil
end

local function extract_at(s, start)
  local len = #s
  local i = start
  while i <= len do
    local b = s:byte(i)
    if b <= 32 or b == 60 or b == 62 or b == 34 or b == 39 or b == 96 then break end
    i = i + 1
  end
  return s:sub(start, i - 1)
end

local function urls_from_text(text, add)
  if type(text) ~= "string" or text == "" then return end
  local pos = 1
  while pos <= #text do
    local start = find_next(text, pos)
    if not start then break end
    local raw = extract_at(text, start)
    local url = clean_url(raw)
    if url then add(url) end
    pos = start + (#raw > 0 and #raw or 1) + 1
  end
end

local function urls_from_list(list, add)
  if not list then return end
  local ok = pcall(function()
    for i = 1, #list do
      local v = list[i]
      if type(v) == "string" then urls_from_text(v, add) end
    end
  end)
  if not ok and type(list) == "userdata" then
    pcall(function()
      local n = tonumber(list.Length) or 0
      for i = 0, n - 1 do
        local v = list:GetValue(i)
        if type(v) == "string" then urls_from_text(v, add) end
      end
    end)
  end
end

function on_context_menu()
  local urls, seen = {}, {}
  local function add(url)
    if not seen[url] then
      seen[url] = true
      urls[#urls + 1] = url
    end
  end

  local sel = ""
  if type(page) == "table" and type(page.selected_text) == "function" then
    sel = trim(page.selected_text() or "")
  end

  if sel ~= "" then
    urls_from_text(sel, add)
  elseif type(page) == "table" then
    if type(page.text) == "function" then urls_from_text(page.text(), add) end
    if type(page.links) == "function" then urls_from_list(page.links(), add) end
    if type(page.images) == "function" then urls_from_list(page.images(), add) end
  end

  if #urls == 0 then
    if type(ui) == "table" and type(ui.alert) == "function" then
      ui.alert("No URLs found")
    end
    return
  end

  if type(clipboard) == "table" and type(clipboard.set_text) == "function" then
    clipboard.set_text(table.concat(urls, "\n"))
  end
  if type(ui) == "table" and type(ui.alert) == "function" then
    ui.alert("Copied " .. #urls .. " URL" .. (#urls == 1 and "" or "s"))
  end
end

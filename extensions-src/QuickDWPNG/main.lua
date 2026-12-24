-- Quick Download Image as PNG: convert the image under the cursor and save it as PNG.

local IMAGE_EXT = "png|jpe?g|gif|bmp|webp|svg|ico|avif|tiff?|jfif|heic|heif"

local function trim(s)
  return (s:gsub("^%s+", ""):gsub("%s+$", ""))
end

local function clean_candidate(raw)
  if type(raw) ~= "string" then return nil end
  local s = trim(raw)
  s = s:gsub("[%s,.;:!?%)%]%}%>\"']+$", "")
  s = s:gsub("&[a-zA-Z0-9#]+;?$", "")
  s = trim(s)
  local low = s:lower()
  if not (low:match("^https?://%S") or low:match("^data:image/")) then return nil end
  if s:find("%s") then return nil end
  return s
end

local function is_image_url(url)
  local low = url:lower()
  if low:match("^data:image/") then return true end
  local path = low:match("^https?://[^?#]+") or low
  return path:match("%.(" .. IMAGE_EXT .. ")$") ~= nil
end

local function first_from_list(list)
  if not list then return nil end
  local ok, found = pcall(function()
    if type(list) ~= "table" then return nil end
    for i = 1, #list do
      local url = clean_candidate(list[i])
      if url and is_image_url(url) then return url end
    end
    return nil
  end)
  if ok and found then return found end
  if type(list) == "userdata" then
    pcall(function()
      local n = tonumber(list.Length) or 0
      for i = 0, n - 1 do
        local url = clean_candidate(list:GetValue(i))
        if url and is_image_url(url) then found = url; break end
      end
    end)
  end
  return found
end

local function first_image_in_text(text)
  if type(text) ~= "string" or text == "" then return nil end
  local low = text:lower()
  local pos = 1
  while pos <= #text do
    local a = low:find("https?://", pos)
    local b = low:find("data:image/", pos, true)
    local start = a
    if b and (not start or b < start) then start = b end
    if not start then break end
    local stop = text:find("[%s<>\"'`]", start) or (#text + 1)
    local url = clean_candidate(text:sub(start, stop - 1))
    if url and is_image_url(url) then return url end
    pos = start + 1
  end
  return nil
end

local function suggested_name(url)
  if url:lower():match("^data:image/") then return "image.png" end
  local path = url:match("^https?://[^?#]+") or url
  local file = path:match("[^/]+$") or ""
  file = file:gsub("%%(%x%x)", function(h) return string.char(tonumber(h, 16)) end)
  file = file:gsub("[^%w%.%-_]", "_"):gsub("^%.+", ""):gsub("%.+$", "")
  local base = file:match("^(.*)%.[^%.]+$") or file
  if base == "" then base = "image" end
  return base .. ".png"
end

function on_context_menu()
  local url = nil

  local tag = ""
  if type(page) == "table" and type(page.context_tag) == "function" then
    tag = tostring(page.context_tag() or ""):lower()
  end

  if tag == "img" and type(page.context_src) == "function" then
    url = clean_candidate(page.context_src())
  end

  if not url and type(page.context_href) == "function" then
    local href = clean_candidate(page.context_href())
    if href and is_image_url(href) then url = href end
  end

  if not url and type(page.images) == "function" then
    url = first_from_list(page.images())
  end

  if not url and type(page.text) == "function" then
    url = first_image_in_text(page.text())
  end

  if not url then
    if type(ui) == "table" and type(ui.alert) == "function" then
      ui.alert("No image found under the cursor.")
    end
    return
  end

  local name = suggested_name(url)
  local ok, result = pcall(function()
    return images.convert_and_save(url, name)
  end)

  if type(ui) == "table" and type(ui.alert) == "function" then
    if ok and result ~= false then
      ui.alert("Saved image as " .. name)
    else
      local reason = ok and "conversion failed" or tostring(result)
      ui.alert("Could not save image as PNG: " .. reason)
    end
  end
end
